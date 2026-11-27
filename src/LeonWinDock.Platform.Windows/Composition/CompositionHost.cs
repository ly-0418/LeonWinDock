using LeonWinDock.Platform.Windows.Interop;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Content;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;

namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>
/// 基于 Windows App SDK 合成引擎的桌面合成宿主：绑定 Win32 窗口句柄，
/// 通过 <see cref="ContentIsland"/> 与 <see cref="DesktopAttachedSiteBridge"/>
/// 把根容器视觉树挂到窗口，并管理资源释放。所有成员必须在绑定线程上使用。
/// </summary>
public sealed class CompositionHost : ICompositionHost, IDisposable
{
    private Compositor? _compositor;
    private ContentIsland? _island;
    private DesktopAttachedSiteBridge? _bridge;
    private InputPointerSource? _pointerSource;
    private DispatcherQueueScope? _dispatcherQueueScope;
    private CompositionVisualNode? _root;
    private CompositionPngRenderer? _iconRenderer;
    private nint _windowHandle;
    private int _ownerThreadId = -1;
    private bool _disposed;

    /// <summary>仅供集成测试：让下一次 renderer 创建以受控异常失败。</summary>
    internal bool FailNextCreateIconRendererForTest { get; set; }

    /// <summary>当前系统是否启用桌面合成。Windows 10 及以上由 DWM 提供该能力。</summary>
    public bool IsSupported
    {
        get
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            {
                return false;
            }

            try
            {
                return NativeMethods.DwmIsCompositionEnabled(out var enabled) == 0 && enabled;
            }
            catch (DllNotFoundException)
            {
                return false;
            }
        }
    }

    /// <summary>是否已绑定窗口。</summary>
    public bool IsAttached => _island is not null;

    /// <summary>
    /// 内容区的指针源是否已创建并订阅。绑定成功后在显示窗口之前即为 true，清理后为 false。
    /// <para>
    /// 它只表示“已订阅”，不表示“输入已生效”：阶段三点一实测，桥接连接之后约 180～230 ms 内
    /// 指针输入仍以普通窗口消息到达窗口消息过程，不会进入 <see cref="PointerInput"/>，之后才由内容区接管。
    /// </para>
    /// </summary>
    public bool IsPointerInputAttached => _pointerSource is not null;

    /// <summary>已绑定的窗口句柄，未绑定时为 0。</summary>
    public nint WindowHandle => _windowHandle;

    /// <summary>根容器视觉对象。</summary>
    public CompositionVisualNode Root => _root
        ?? throw new InvalidOperationException("Composition 尚未绑定窗口。");

    /// <summary>
    /// 合成内容区收到的指针输入，在绑定线程上触发，坐标为 DIP。需要响应鼠标的调用方应使用本事件。
    /// <para>
    /// 连接稳定后，真实鼠标输入由桥接层直接送入内容区，不再经过窗口自己的消息过程
    /// （窗口消息里只剩投递的消息）。例外是刚连接的一小段时间：阶段三点一实测，桥接连接后约 180～230 ms 内
    /// 输入通道尚未生效，这期间的真实鼠标输入会以普通窗口消息（WM_MOUSEMOVE 等）到达窗口消息过程，本事件收不到。
    /// ContentIsland.IsConnected 在这段时间内已经为 true，不能用来判断输入是否已生效。
    /// </para>
    /// </summary>
    public event EventHandler<IslandPointerEventArgs>? PointerInput;

    /// <summary>把合成内容绑定到窗口句柄。重复绑定同一窗口为幂等操作。</summary>
    public void Attach(nint windowHandle)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (windowHandle == 0)
        {
            throw new CompositionInitializationException("窗口句柄无效，无法绑定合成内容。");
        }

        if (_ownerThreadId != -1 && _ownerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"Composition 只能在绑定线程（{_ownerThreadId}）上操作，当前线程为 {Environment.CurrentManagedThreadId}。");
        }

        if (_island is not null)
        {
            if (_windowHandle == windowHandle)
            {
                return;
            }

            throw new InvalidOperationException("Composition 已绑定到其他窗口，请先调用 Detach。");
        }

        if (!IsSupported)
        {
            throw new CompositionInitializationException("当前系统的桌面合成不可用，无法初始化 Composition。");
        }

        Compositor? compositor = null;
        CompositionVisualNode? root = null;
        ContentIsland? island = null;
        DesktopAttachedSiteBridge? bridge = null;

        try
        {
            // 非打包进程必须先引导 Windows App Runtime，Composition 与 DispatcherQueue 均由它提供。
            WindowsAppRuntimeBootstrap.EnsureInitialized();
            // Compositor 要求创建线程已初始化 DispatcherQueue，且队列需先于 Compositor 建立。
            _dispatcherQueueScope ??= DispatcherQueueScope.Ensure();

            compositor = new Compositor();
            root = new CompositionVisualNode(
                compositor,
                compositor.CreateContainerVisual(),
                Environment.CurrentManagedThreadId);
            island = ContentIsland.Create(root.Native);
            bridge = DesktopAttachedSiteBridge.CreateFromWindowId(
                _dispatcherQueueScope.Queue,
                Win32Interop.GetWindowIdFromWindow((nint)windowHandle));
            bridge.Connect(island);

            // 桥接层接管了窗口的指针输入，内容区的指针源是取得真实鼠标输入的正式入口。
            // 指针源由内容区持有，这里只订阅事件，不需要也不允许单独释放它。
            // 必须在绑定窗口时立即创建并订阅：InputPointerSource.GetForIsland 是惰性创建的，创建后极短时间内
            // 到达的指针事件不会被送出（阶段三点一在连接已稳定的前提下实测：间隔约 3 ms 内丢失，16 ms 起正常）。
            // 但这不等于“连接后马上就有输入”：连接本身还有约 180～230 ms 的输入空窗，见 PointerInput 的说明。
            var pointerSource = InputPointerSource.GetForIsland(island);
            pointerSource.PointerEntered += OnPointerEntered;
            pointerSource.PointerMoved += OnPointerMoved;
            pointerSource.PointerExited += OnPointerExited;
            pointerSource.PointerPressed += OnPointerPressed;
            pointerSource.PointerReleased += OnPointerReleased;
            pointerSource.PointerCaptureLost += OnPointerCaptureLost;

            _pointerSource = pointerSource;
            _compositor = compositor;
            _island = island;
            _bridge = bridge;
            _root = root;
            _windowHandle = windowHandle;
            _ownerThreadId = Environment.CurrentManagedThreadId;
        }
        catch (CompositionInitializationException)
        {
            root?.Dispose();
            bridge?.Dispose();
            island?.Dispose();
            compositor?.Dispose();
            throw;
        }
        catch (Exception exception)
        {
            root?.Dispose();
            bridge?.Dispose();
            island?.Dispose();
            compositor?.Dispose();
            throw new CompositionInitializationException("初始化 Composition 失败。", exception);
        }
    }

    /// <summary>解除窗口绑定并释放合成资源，可重复调用。</summary>
    public void Detach()
    {
        if (_disposed)
        {
            return;
        }

        if (_ownerThreadId != -1 && _ownerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"Composition 只能在绑定线程（{_ownerThreadId}）上释放，当前线程为 {Environment.CurrentManagedThreadId}。");
        }

        Cleanup();
    }

    /// <summary>
    /// 让根视觉对象覆盖指定尺寸，并把合成内容区请求为同样大小。
    /// 单位是 DIP：合成树按窗口 DPI 自动做光栅化缩放，不感知 DPI 的进程里 1 DIP 等于 1 像素。
    /// </summary>
    public void Resize(float width, float height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var root = _root ?? throw new InvalidOperationException("Composition 尚未绑定窗口。");
        root.SetBounds(0f, 0f, width, height);
        _island!.RequestSize(new System.Numerics.Vector2(width, height));
    }

    /// <summary>创建容器视觉对象。调用方负责挂到视觉树或自行释放。</summary>
    public CompositionVisualNode CreateContainerVisual()
    {
        EnsureAttached();
        return new CompositionVisualNode(_compositor!, _compositor!.CreateContainerVisual(), _ownerThreadId);
    }

    /// <summary>创建纯色 SpriteVisual。调用方负责挂到视觉树或自行释放。</summary>
    public CompositionVisualNode CreateSpriteVisual(RgbaColor color)
    {
        EnsureAttached();
        var visual = new CompositionVisualNode(_compositor!, _compositor!.CreateSpriteVisual(), _ownerThreadId);
        visual.SetColor(color);
        return visual;
    }

    /// <summary>创建圆角矩形视觉节点，几何尺寸在创建时固定。调用方负责挂到视觉树或自行释放。</summary>
    public CompositionVisualNode CreateRoundedRectangle(float width, float height, float radius, RgbaColor color)
    {
        EnsureAttached();
        return CompositionVisualNode.CreateRoundedRectangle(_compositor!, _ownerThreadId, width, height, radius, color);
    }

    /// <summary>当前仍存活的图标节点数，仅供释放验证与诊断使用。</summary>
    public int ActiveIconNodeCount => _iconRenderer?.ActiveIconNodeCount ?? 0;

    /// <summary>
    /// 把 provider 的完成续体切回宿主线程。宿主已 detach/dispose 时返回 false；
    /// 已经在宿主线程时直接执行并返回 true。
    /// </summary>
    public bool TryScheduleOwnerThread(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_disposed || _island is null)
        {
            return false;
        }

        if (Environment.CurrentManagedThreadId == _ownerThreadId)
        {
            action();
            return true;
        }

        var queue = _dispatcherQueueScope?.Queue;
        return queue is not null && queue.TryEnqueue(() =>
        {
            if (!_disposed && _island is not null)
            {
                action();
            }
        });
    }

    /// <summary>
    /// 总是把动作投递到宿主拥有线程，即使当前已经在拥有线程也只入队。
    /// 用于设备丢失等“不能在失败调用栈内同步重建”的恢复路径。
    /// </summary>
    public bool TryPostOwnerThread(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_disposed || _island is null)
        {
            return false;
        }

        var queue = _dispatcherQueueScope?.Queue;
        return queue is not null && queue.TryEnqueue(() =>
        {
            if (!_disposed && _island is not null)
            {
                action();
            }
        });
    }

    /// <summary>
    /// 获取本宿主的唯一 PNG renderer。重复调用抛出 <see cref="InvalidOperationException"/>；
    /// 调用方不得在未释放节点前释放 renderer。
    /// </summary>
    public CompositionPngRenderer CreateIconRenderer()
    {
        EnsureAttached();
        if (_iconRenderer is not null)
        {
            throw new InvalidOperationException("当前 CompositionHost 已经有一个图标 renderer；必须先释放旧实例。");
        }

        if (FailNextCreateIconRendererForTest)
        {
            FailNextCreateIconRendererForTest = false;
            throw new InvalidOperationException("测试注入：图标 renderer 重建失败。");
        }

        _iconRenderer = new CompositionPngRenderer(_compositor!, _ownerThreadId);
        return _iconRenderer;
    }

    /// <summary>释放当前 renderer；设备丢失重建时由 Dock 在无可存活节点后调用。</summary>
    public void ReleaseIconRenderer()
    {
        if (_iconRenderer is null)
        {
            return;
        }

        if (_ownerThreadId != -1 && _ownerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"Composition icon renderer 只能在绑定线程（{_ownerThreadId}）上释放，当前线程为 {Environment.CurrentManagedThreadId}。");
        }

        _iconRenderer.Dispose();
        _iconRenderer = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Detach();
        _dispatcherQueueScope?.Dispose();
        _dispatcherQueueScope = null;
        _disposed = true;
    }

    private void EnsureAttached()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_island is null)
        {
            throw new InvalidOperationException("Composition 尚未绑定窗口。");
        }
    }

    private void Cleanup()
    {
        if (_iconRenderer?.ActiveIconNodeCount > 0)
        {
            throw new InvalidOperationException("仍有图标节点存活，必须先由 Dock 释放节点，再释放 CompositionHost。");
        }

        // 先解除指针事件订阅，避免内容区释放过程中回调到已释放的订阅方。
        if (_pointerSource is not null)
        {
            _pointerSource.PointerEntered -= OnPointerEntered;
            _pointerSource.PointerMoved -= OnPointerMoved;
            _pointerSource.PointerExited -= OnPointerExited;
            _pointerSource.PointerPressed -= OnPointerPressed;
            _pointerSource.PointerReleased -= OnPointerReleased;
            _pointerSource.PointerCaptureLost -= OnPointerCaptureLost;
            _pointerSource = null;
        }

        // 图标节点已由 Dock 先释放；这里再释放 renderer，最后释放根视觉树。
        _iconRenderer?.Dispose();
        _iconRenderer = null;

        _root?.Dispose();
        _root = null;

        _bridge?.Dispose();
        _bridge = null;

        _island?.Dispose();
        _island = null;

        _compositor?.Dispose();
        _compositor = null;

        _windowHandle = 0;
        _ownerThreadId = -1;
    }

    private void OnPointerEntered(InputPointerSource sender, PointerEventArgs e) => RaisePointer(PointerInputKind.Entered, e);

    private void OnPointerMoved(InputPointerSource sender, PointerEventArgs e) => RaisePointer(PointerInputKind.Moved, e);

    private void OnPointerExited(InputPointerSource sender, PointerEventArgs e) => RaisePointer(PointerInputKind.Exited, e);

    private void OnPointerPressed(InputPointerSource sender, PointerEventArgs e) => RaisePointer(PointerInputKind.Pressed, e);

    private void OnPointerReleased(InputPointerSource sender, PointerEventArgs e) => RaisePointer(PointerInputKind.Released, e);

    private void OnPointerCaptureLost(InputPointerSource sender, PointerEventArgs e) => RaisePointer(PointerInputKind.CaptureLost, e);

    private void RaisePointer(PointerInputKind kind, PointerEventArgs e)
    {
        var handler = PointerInput;
        if (handler is null)
        {
            return;
        }

        var point = e.CurrentPoint;
        var properties = point.Properties;
        handler(this, new IslandPointerEventArgs(
            kind,
            point.PointerId,
            (float)point.Position.X,
            (float)point.Position.Y,
            properties.IsLeftButtonPressed,
            properties.IsRightButtonPressed,
            properties.IsMiddleButtonPressed));
    }
}
