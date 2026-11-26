using LeonWinDock.Core.Diagnostics;
using LeonWinDock.Core.Modules;
using LeonWinDock.Platform.Windows.Composition;

namespace LeonWinDock.Dock;

/// <summary>
/// Dock 模块：协调窗口、布局、视觉树与交互，并以 <see cref="IModule"/> 接入宿主。
/// <para>
/// 线程模型：调用 <see cref="StartAsync"/> 的线程成为窗口拥有线程，之后的显示、隐藏、
/// 消息循环与资源释放都在该线程上完成；其他线程只能调用 <see cref="RequestClose"/>、
/// <see cref="StopAsync"/> 与 <see cref="GetDiagnostics"/>。
/// </para>
/// <para>
/// 生命周期：窗口关闭（无论由本模块发起还是外部投递 WM_CLOSE）后，模块在拥有线程上
/// 依次释放交互控制器、视觉树、合成宿主与窗口宿主，随后进入已停止状态；
/// <see cref="StopAsync"/> 可重复调用，第二次及以后立即完成。
/// </para>
/// </summary>
public sealed class DockModule : IModule, IDisposable
{
    private readonly DockOptions _options;
    private readonly ILogSink? _log;
    private readonly DockInputMode _inputMode;
    private readonly TaskCompletionSource _stoppedCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private DockWindow? _window;
    private CompositionHost? _composition;
    private DockVisualTree? _visuals;
    private DockInteractionState? _state;
    private DockInteractionController? _controller;
    private IslandPointerAdapter? _islandAdapter;
    private WindowMessagePointerAdapter? _messageAdapter;
    private DockInputCoordinator? _inputRouting;
    private IReadOnlyList<DockItem> _items = [];
    private DockLayout? _layout;
    private DockWindowPlacement _placement;
    private int _ownerThreadId = -1;
    private bool _started;
    private volatile bool _stopped;
    private bool _loopRunning;
    private bool _disposed;

    /// <param name="options">Dock 配置；为 null 时使用默认配置。</param>
    /// <param name="log">日志输出；为 null 时不记录日志。</param>
    public DockModule(DockOptions? options = null, ILogSink? log = null)
        : this(options, log, DockInputMode.IslandPointer)
    {
    }

    /// <summary>仅供测试使用：显式选择输入来源，例如同时接入窗口消息适配器以用 PostMessage 注入输入。</summary>
    internal DockModule(DockOptions? options, ILogSink? log, DockInputMode inputMode)
    {
        _options = options ?? DockOptions.Default;
        _log = log;
        _inputMode = inputMode;
    }

    /// <inheritdoc />
    public string Name => "Dock";

    /// <summary>在某个项目上完成了点击。在窗口拥有线程上触发。</summary>
    public event EventHandler<DockItemInvokedEventArgs>? ItemInvoked;

    /// <summary>在面板上点击了右键。在窗口拥有线程上触发。</summary>
    public event EventHandler? ContextMenuRequested;

    /// <summary>是否已启动且尚未停止。</summary>
    public bool IsStarted => _started && !_stopped;

    /// <summary>窗口拥有线程的托管线程 ID，未启动时为 -1。</summary>
    public int OwnerThreadId => _ownerThreadId;

    /// <summary>
    /// 创建 Dock 窗口并绑定 Composition。必须在将要运行窗口消息循环的线程上调用。
    /// 本方法同步完成窗口与合成树的创建（都是短操作，不含 I/O）：窗口只能在它的拥有线程上创建，
    /// 这里的同步是 HWND 线程亲和性的要求，不是阻塞等待。
    /// </summary>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_started)
        {
            throw new InvalidOperationException(_stopped ? "Dock 模块已经停止，不能重复启动。" : "Dock 模块已经启动。");
        }

        StartCore();
        _started = true;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 停止模块：请求关闭窗口并释放资源。可重复调用，也可从任意线程调用。
    /// 在拥有线程上且消息循环未运行时会同步销毁窗口并立即完成；
    /// 其余情况返回在窗口实际关闭、资源释放完成后才完成的任务。
    /// </summary>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var window = _window;
        if (!_started || _stopped || window is null)
        {
            return Task.CompletedTask;
        }

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            // 非拥有线程不能销毁窗口或释放合成对象，只能投递关闭请求，由拥有线程完成清理。
            window.RequestClose();
            return _stoppedCompletion.Task;
        }

        if (!_loopRunning)
        {
            // 拥有线程上没有消息循环在分发：同步销毁，关闭回调随即完成全部清理。
            window.Window.Destroy();
            return Task.CompletedTask;
        }

        window.RequestClose();
        return _stoppedCompletion.Task;
    }

    /// <summary>显示 Dock 窗口。</summary>
    public void Show()
    {
        EnsureWindow("显示");
        _window!.Show();

        // 桥接连接后仍有一小段输入空窗（阶段三点一实测约 180～240 ms）。
        // 显示之后先由窗口消息兜住这段时间的鼠标，首个内容区事件到达时自动切换并停用回退。
        _inputRouting?.OnWindowShown();
    }

    /// <summary>隐藏 Dock 窗口，并清空悬停与按下状态。</summary>
    public void Hide()
    {
        EnsureWindow("隐藏");
        _controller?.Reset();
        _inputRouting?.OnWindowHidden();
        _window!.Hide();
    }

    /// <summary>请求关闭 Dock 窗口，可从任意线程调用。返回是否成功投递关闭请求。</summary>
    public bool RequestClose() => _window?.RequestClose() ?? false;

    /// <summary>
    /// 在当前线程运行窗口消息循环，直到窗口关闭。当前线程必须是启动模块的线程。
    /// 返回消息循环的退出码。
    /// </summary>
    public int RunMessageLoop()
    {
        var window = _window ?? throw new InvalidOperationException("Dock 模块尚未启动或已经停止。");
        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            throw new InvalidOperationException(
                $"Dock 消息循环只能在窗口拥有线程（{_ownerThreadId}）上运行，当前线程为 {Environment.CurrentManagedThreadId}。");
        }

        if (_stopped)
        {
            return 0;
        }

        _loopRunning = true;
        try
        {
            return window.RunMessageLoop();
        }
        finally
        {
            _loopRunning = false;
        }
    }

    /// <summary>返回当前运行状态快照，可从任意线程调用。</summary>
    public DockDiagnostics GetDiagnostics()
    {        var window = _window;
        var composition = _composition;
        var layout = _layout;
        var state = _state;
        var controller = _controller;

        return new DockDiagnostics
        {
            ItemCount = _items.Count,
            HoveredIndex = state?.HoveredIndex ?? -1,
            PressedIndex = state?.PressedIndex ?? -1,
            IsDragging = state?.IsDragging ?? false,
            IsWindowCreated = window?.Window.IsCreated ?? false,
            IsWindowVisible = window?.Window.IsVisible ?? false,
            IsCompositionAttached = composition?.IsAttached ?? false,
            WindowHandle = window?.Handle ?? 0,
            WindowLeft = _placement.X,
            WindowTop = _placement.Y,
            WindowWidth = _placement.Width,
            WindowHeight = _placement.Height,
            Scale = window?.Scale ?? 1f,
            IsPointerInputAttached = composition?.IsPointerInputAttached ?? false,
            InputPhase = _inputRouting?.Phase ?? DockInputPhase.IslandOnly,
            IsWindowMessageFallbackActive = _inputRouting?.IsWindowFallbackActive ?? _messageAdapter is not null,
            IslandInputObserved = _inputRouting?.IslandInputObserved ?? false,
            ItemSizeDip = layout?.ItemSize ?? 0f,
            PanelWidthDip = layout?.PanelWidth ?? 0f,
            PanelHeightDip = layout?.PanelHeight ?? 0f,
            PointerXDip = controller?.PointerXDip ?? float.NaN,
            IsJellyActive = controller?.IsJellyActive ?? false,
            JellyTargets = controller is null ? Array.Empty<DockJellyTarget>() : controller.CurrentTargets.ToArray(),
        };
    }

    /// <summary>
    /// 仅供完整模块测试：通过正式的内容区指针协同器注入一个已经是 DIP 的事件。
    /// 不改变默认生产输入路径，也不启用第二条输入适配器。
    /// </summary>
    internal bool InjectIslandPointerForTest(in DockPointerEvent input)
    {
        if (_disposed || _stopped || _inputRouting is null)
        {
            return false;
        }

        _inputRouting.HandleIslandInput(input);
        return true;
    }

    /// <summary>仅供完整模块测试：读取指定项目是否仍有 Jelly 动画在运行。</summary>
    internal bool IsItemJellyAnimatingForTest(int index)
        => _visuals?.IsItemJellyAnimating(index) ?? false;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        var window = _window;
        if (window is not null && !_stopped)
        {
            if (Environment.CurrentManagedThreadId != _ownerThreadId)
            {
                // 非拥有线程无法同步释放原生资源：只投递关闭请求，等待拥有线程完成清理。
                window.RequestClose();
                return;
            }

            // 触发关闭回调，由它统一完成交互、视觉、合成与窗口的释放。
            window.Window.Destroy();
        }

        ItemInvoked = null;
        ContextMenuRequested = null;
        _disposed = true;
    }

    private void StartCore()
    {
        var ownerThreadId = Environment.CurrentManagedThreadId;
        var window = DockWindow.Create(_options);
        CompositionHost? composition = null;
        IslandPointerAdapter? islandAdapter = null;
        WindowMessagePointerAdapter? messageAdapter = null;
        DockInputCoordinator? inputRouting = null;

        try
        {
            var items = _options.Items;
            var layout = DockLayout.Arrange(_options.Layout, items.Count, window.ClientWidthDip, window.ClientHeightDip);

            composition = new CompositionHost();
            composition.Attach(window.Handle);
            composition.Resize(layout.PanelWidth, layout.PanelHeight);

            var visuals = DockVisualTree.Create(composition, layout, _options.Theme, _options.PanelCornerRadiusDip);
            var state = new DockInteractionState(_options.Layout);
            state.HoverChanged += OnHoverChanged;
            state.ItemInvoked += OnItemInvoked;
            state.ContextMenuRequested += OnContextMenuRequested;

            var jelly = new DockJellyModel(
                layout,
                DockJellyParameters.Default with { PressScale = _options.Layout.PressScale });
            var controller = new DockInteractionController(
                layout,
                state,
                _options.Animation,
                visuals.SetItemJellyTarget,
                jelly);

            // 真实鼠标输入只来自合成内容区的指针源，它是正常运行时的唯一来源。
            // 桥接连接后仍有约 180～240 ms 的输入空窗，因此默认模式在显示窗口后临时启用窗口消息回退：
            // 协同器保证任意时刻只有一个路径在处理输入，首个内容区事件到达后立即停用回退。
            // 窗口消息适配器直接接入只在显式要求时使用（测试用 PostMessage 注入），这里保持原有测试行为。
            if (_inputMode == DockInputMode.IslandPointer)
            {
                inputRouting = new DockInputCoordinator(controller, window.Window, window.Scale, _log);
                islandAdapter = new IslandPointerAdapter(
                    composition,
                    controller,
                    inputRouting.HandleIslandInput,
                    inputRouting.ButtonState);
            }
            else
            {
                islandAdapter = new IslandPointerAdapter(composition, controller);
                messageAdapter = new WindowMessagePointerAdapter(window.Window, window.Scale, controller);
            }

            window.Window.Closed += OnWindowClosed;

            _items = items;
            _layout = layout;
            _placement = window.Placement;
            _window = window;
            _composition = composition;
            _visuals = visuals;
            _state = state;
            _controller = controller;
            _islandAdapter = islandAdapter;
            _messageAdapter = messageAdapter;
            _inputRouting = inputRouting;
            _ownerThreadId = ownerThreadId;

            _log?.Write(LogLevel.Information, Name, $"Dock 已创建：{layout.ItemCount} 个项目，图标 {layout.ItemSize:0.#} DIP，窗口 {_placement.Width}×{_placement.Height} 像素，缩放 {window.Scale:0.##}。");
        }
        catch (Exception exception)
        {
            // 启动失败：按与关闭相同的顺序释放已创建的资源，不留下窗口或合成对象。
            inputRouting?.Dispose();
            messageAdapter?.Dispose();
            islandAdapter?.Dispose();
            composition?.Dispose();
            window.Window.Closed -= OnWindowClosed;
            window.Dispose();
            _log?.Write(LogLevel.Error, Name, $"Dock 启动失败：{exception.Message}");
            throw;
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        ReleaseComposition();
        DisposeWindow();
        _stopped = true;
        _stoppedCompletion.TrySetResult();
        _log?.Write(LogLevel.Information, Name, "Dock 窗口已关闭，资源已释放。");
    }

    private void ReleaseComposition()
    {
        // 顺序固定：先停交互并复位状态（此时视觉节点仍可用），再释放视觉树、合成宿主。
        // 适配器先退订：窗口销毁过程中到达的指针事件或窗口消息不会再进入状态机。
        _islandAdapter?.Dispose();
        _islandAdapter = null;

        // 启动阶段的输入路径协同器持有窗口消息临时回退，先停它，再释放控制器。
        _inputRouting?.Dispose();
        _inputRouting = null;

        _messageAdapter?.Dispose();
        _messageAdapter = null;

        if (_controller is not null)
        {
            _controller.Dispose();
            _controller = null;
        }

        if (_state is not null)
        {
            _state.HoverChanged -= OnHoverChanged;
            _state.ItemInvoked -= OnItemInvoked;
            _state.ContextMenuRequested -= OnContextMenuRequested;
            _state = null;
        }

        _visuals?.Dispose();
        _visuals = null;

        if (_composition is not null)
        {
            _composition.Dispose();
            _composition = null;
        }
    }

    private void DisposeWindow()
    {
        if (_window is not null)
        {
            _window.Window.Closed -= OnWindowClosed;
            _window.Dispose();
            _window = null;
        }
    }

    private void EnsureWindow(string action)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var window = _window;
        if (window is null || _stopped)
        {
            throw new InvalidOperationException($"Dock 模块尚未启动或已经停止，无法{action}。");
        }

        if (window.Window.OwnerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"Dock 窗口只能在拥有线程（{window.Window.OwnerThreadId}）上{action}，当前线程为 {Environment.CurrentManagedThreadId}。");
        }
    }

    private void OnHoverChanged(int index, bool isHovered, float targetScale)
    {
        _log?.Write(LogLevel.Debug, Name, $"项目 {index}（{_items[index].Id}）{(isHovered ? "悬停" : "恢复")}，目标缩放 {targetScale:0.##}。");
    }

    private void OnItemInvoked(int index)
    {
        var item = _items[index];
        _log?.Write(LogLevel.Information, Name, $"项目 {index}（{item.Id}）被点击。");
        ItemInvoked?.Invoke(this, new DockItemInvokedEventArgs(index, item));
    }

    private void OnContextMenuRequested()
    {
        _log?.Write(LogLevel.Information, Name, "请求右键菜单。");
        ContextMenuRequested?.Invoke(this, EventArgs.Empty);
    }
}
