using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Diagnostics;
using LeonWinDock.Core.Modules;
using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Windowing;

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
    private readonly IAppIconProvider? _iconProvider;
    private readonly IReadOnlyList<DockIconBinding>? _iconBindings;
    private readonly TaskCompletionSource _stoppedCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private DockWindow? _window;
    private CompositionHost? _composition;
    private CompositionPngRenderer? _iconRenderer;
    private DockVisualTree? _visuals;
    private DockInteractionState? _state;
    private DockInteractionController? _controller;
    private IslandPointerAdapter? _islandAdapter;
    private WindowMessagePointerAdapter? _messageAdapter;
    private DockInputCoordinator? _inputRouting;
    private IReadOnlyList<DockItem> _items = [];
    private DockLayout? _layout;
    private readonly HashSet<int> _waveRegionIndices = [];
    private readonly Dictionary<int, int> _waveRegionRetractVersions = [];
    private DockWindowPlacement _placement;
    private int _ownerThreadId = -1;
    private int _dpiGeneration = 1;
    private bool _iconRecoveryPending;
    private bool _iconRecoveryFailed;
    private int _iconRecoveryAttempts;
    private bool _started;
    private volatile bool _stopped;
    private bool _loopRunning;
    private bool _disposed;

    /// <param name="options">Dock 配置；为 null 时使用默认配置。</param>
    /// <param name="log">日志输出；为 null 时不记录日志。</param>
    public DockModule(DockOptions? options = null, ILogSink? log = null)
        : this(options, log, null, null, DockInputMode.IslandPointer)
    {
    }

    /// <summary>
    /// 生产装配入口：Shell 注入唯一 provider 与每个 Dock 项的图标输入。
    /// Dock 不拥有 provider，也不在此处 Dispose 它。
    /// </summary>
    public DockModule(
        DockOptions? options,
        ILogSink? log,
        IAppIconProvider? iconProvider,
        IReadOnlyList<DockIconBinding>? iconBindings)
        : this(options, log, iconProvider, iconBindings, DockInputMode.IslandPointer)
    {
    }

    /// <summary>仅供测试使用：显式选择输入来源，例如同时接入窗口消息适配器以用 PostMessage 注入输入。</summary>
    internal DockModule(DockOptions? options, ILogSink? log, DockInputMode inputMode)
        : this(options, log, null, null, inputMode)
    {
    }

    internal DockModule(
        DockOptions? options,
        ILogSink? log,
        IAppIconProvider? iconProvider,
        IReadOnlyList<DockIconBinding>? iconBindings,
        DockInputMode inputMode)
    {
        _options = options ?? DockOptions.Default;
        _log = log;
        _inputMode = inputMode;
        _iconProvider = iconProvider;
        _iconBindings = iconBindings;
    }

    /// <inheritdoc />
    public string Name => "Dock";

    /// <summary>在某个项目上完成了点击。在窗口拥有线程上触发。</summary>
    public event EventHandler<DockItemInvokedEventArgs>? ItemInvoked;

    /// <summary>在面板上点击了右键。在窗口拥有线程上触发。</summary>
    public event EventHandler? ContextMenuRequested;

    /// <summary>
    /// 诊断用：转发底层原生窗口的 DPI/显示变化消息观测。
    /// 默认无订阅者，不改变 DPI 处理逻辑；仅用于在线诊断开关。
    /// </summary>
    public event EventHandler<WindowMessageTraceEventArgs>? WindowMessageTrace;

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

        // Show 之后 SDK 桌面桥接层可能才完成窗口子类安装；再刷新一次，确保过滤器在顶层。
        if (!_window.Window.InstallDpiMessageFilter())
        {
            _log?.Write(LogLevel.Warning, Name, "显示后刷新 DPI 消息过滤器失败；在线 DPI 更新可能仍被桥接层拦截。");
        }

        // 桥接连接后仍有一小段输入空窗（阶段三点一实测约 180～240 ms）。
        // 显示之后先由窗口消息兜住这段时间的鼠标，首个内容区事件到达时自动切换并停用回退。
        _inputRouting?.OnWindowShown();
    }

    /// <summary>隐藏 Dock 窗口，并清空悬停与按下状态。</summary>
    public void Hide()
    {
        EnsureWindow("隐藏");
        _controller?.Reset();
        ClearWaveWindowRegion();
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
            IconNodeCount = _visuals?.IconNodeCount ?? 0,
            ReadyIconCount = _visuals?.ReadyIconCount ?? 0,
            PendingIconCount = _visuals?.PendingIconCount ?? 0,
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

    internal bool IsIconReadyForTest(int index)
        => _visuals?.IsIconReadyForTest(index) ?? false;

    internal bool IsGlyphVisibleForTest(int index)
        => _visuals?.IsGlyphVisibleForTest(index) ?? true;

    internal bool IsPlateVisibleForTest(int index)
        => _visuals?.IsPlateVisibleForTest(index) ?? true;

    internal int IconPixelWidthForTest(int index)
        => _visuals?.IconPixelWidthForTest(index) ?? 0;

    internal int TargetPixelSizeForTest(int index)
        => _visuals?.TargetPixelSizeForTest(index) ?? 0;

    internal float DisplaySizeDipForTest(int index)
        => _visuals?.DisplaySizeDipForTest(index) ?? 0f;

    /// <summary>
    /// 测试入口：直接触发窗口 DPI 更新路径，不向合成窗口投递合成 WM_DPICHANGED。
    /// 仅用于桌面集成测试，生产路径仍是 NativeWindow 的 DpiChanged 事件。
    /// </summary>
    internal void ApplyDpiForTest(int dpi)
        => _window?.ApplyDpiForTest(dpi);

    internal int IconRendererGenerationForTest => _iconRenderer?.Generation ?? -1;

    internal bool IconRendererIsLostForTest => _iconRenderer?.IsDeviceLost ?? false;

    internal bool IconRecoveryFailedForTest => _iconRecoveryFailed;

    internal int IconRecoveryAttemptsForTest => _iconRecoveryAttempts;

    /// <summary>测试入口：让下一次 renderer 重建受控失败。</summary>
    internal void FailNextIconRendererRebuildForTest()
    {
        var host = _composition
            ?? throw new InvalidOperationException("Dock 没有可注入重建失败的 CompositionHost。");
        var property = typeof(CompositionHost).GetProperty(
            "FailNextCreateIconRendererForTest",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("找不到 renderer 重建失败注入入口。");
        property.SetValue(host, true);
    }
    internal void ForceIconDeviceLostForTest(int hresult)
    {
        var renderer = _iconRenderer
            ?? throw new InvalidOperationException("Dock 没有可注入设备丢失的图标 renderer。");
        var method = typeof(CompositionPngRenderer).GetMethod(
            "SimulateDeviceLostForTest",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("找不到设备丢失测试注入入口。");
        method.Invoke(renderer, [hresult]);
    }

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
        var items = _options.Items;
        var layout = DockLayout.ArrangeDockBar(
            _options.Layout,
            items.Count,
            _options.PanelWidthDip,
            _options.PanelHeightDip);
        var window = DockWindow.Create(_options, layout);
        CompositionHost? composition = null;
        DockVisualTree? visuals = null;
        IslandPointerAdapter? islandAdapter = null;
        WindowMessagePointerAdapter? messageAdapter = null;
        DockInputCoordinator? inputRouting = null;

        try
        {
            composition = new CompositionHost();
            composition.Attach(window.Handle);

            // Windows App SDK 的桌面桥接层会在 Attach 后替换/子类化顶层窗口过程，并截获真实 WM_DPICHANGED。
            // 这里在桥接层之外再装一层过滤器，只接管 WM_DPICHANGED，其余消息仍转发给原过程。
            if (!window.Window.InstallDpiMessageFilter())
            {
                _log?.Write(LogLevel.Warning, Name, "DPI 消息过滤器安装失败；在线 DPI 更新可能仍被桥接层拦截。");
            }
            else
            {
                _log?.Write(LogLevel.Information, Name, $"DPI 消息过滤器模式：{window.Window.DpiFilterMode}。");
            }

            composition.Resize(layout.WindowWidth, layout.WindowHeight);

            // renderer 创建失败不阻止 Dock/glyph 启动；图标层退化为占位。
            CompositionPngRenderer? renderer = null;
            try
            {
                renderer = composition.CreateIconRenderer();
                renderer.DeviceLost += OnIconRendererDeviceLost;
            }
            catch (Exception exception)
            {
                _log?.Write(LogLevel.Warning, Name, $"Composition 图标 renderer 创建失败，保留 glyph：{exception.Message}");
            }

            visuals = DockVisualTree.Create(
                composition,
                layout,
                _options.Theme,
                _options.PanelCornerRadiusDip,
                _iconBindings,
                _iconProvider,
                renderer,
                window.Scale,
                _options.Layout.HoverScale,
                _log);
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
            controller.TargetsChanged += OnJellyTargetsChanged;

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
            window.Window.MessageTrace += OnWindowMessageTrace;
            window.DpiChanged += OnWindowDpiChanged;

            _items = items;
            _layout = layout;
            _placement = window.Placement;
            _window = window;
            _composition = composition;
            _iconRenderer = renderer;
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
            _iconRenderer?.DeviceLost -= OnIconRendererDeviceLost;
            _iconRenderer = null;
            inputRouting?.Dispose();
            messageAdapter?.Dispose();
            islandAdapter?.Dispose();
            visuals?.Dispose();
            composition?.Dispose();
            window.Window.Closed -= OnWindowClosed;
            window.Window.MessageTrace -= OnWindowMessageTrace;
            window.DpiChanged -= OnWindowDpiChanged;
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

    private void OnWindowMessageTrace(object? sender, WindowMessageTraceEventArgs e)
        => WindowMessageTrace?.Invoke(this, e);

    private void OnWindowDpiChanged(object? sender, DockDpiChangedEventArgs e)
    {
        if (_stopped || _window is null || _visuals is null || _composition is null)
        {
            return;
        }

        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            _log?.Write(LogLevel.Warning, Name, "忽略非拥有线程上的 DPI 变化通知。");
            return;
        }

        var scale = e.Scale;
        var layout = _layout;
        if (layout is null)
        {
            return;
        }

        _dpiGeneration++;
        _placement = e.Placement;
        _controller?.Reset();
        ClearWaveWindowRegion();
        _visuals.ApplyLayout(layout);
        _visuals.UpdateDpi(scale, layout.ItemSize, _dpiGeneration);
        _inputRouting?.UpdateScale(scale);
        _messageAdapter?.UpdateScale(scale);

        // 合成树尺寸使用 DIP；不在 WM_DPICHANGED 分发栈内直接 RequestSize，
        // 而是排到拥有线程下一轮，避免 SDK 内容区在消息分发中重入。
        var composition = _composition;
        var windowWidth = layout.WindowWidth;
        var windowHeight = layout.WindowHeight;
        if (!composition.TryPostOwnerThread(() => composition.Resize(windowWidth, windowHeight)))
        {
            _log?.Write(LogLevel.Warning, Name, "无法排队更新 Composition 内容区尺寸。");
        }

        _log?.Write(
            LogLevel.Information,
            Name,
            $"DPI 变化：缩放 {scale:0.##}，窗口 {e.Placement.Width}×{e.Placement.Height} 像素，"
            + $"客户区 {_window.ClientWidthDip:0.#}×{_window.ClientHeightDip:0.#} DIP，"
            + $"图标目标 {DockIconTarget.Resolve(layout.ItemSize, _options.Layout.HoverScale, scale)} px，代次 {_dpiGeneration}。");
    }

    private void OnIconRendererDeviceLost(object? sender, CompositionDeviceLostEventArgs e)
    {
        if (_stopped || _disposed || _composition is null || _visuals is null)
        {
            return;
        }

        if (_iconRecoveryPending)
        {
            return;
        }

        _iconRecoveryPending = true;
        _log?.Write(
            LogLevel.Warning,
            Name,
            $"图标 renderer 设备丢失：0x{e.HResult:X8}，代次 {e.Generation}；排队重建。");

        // 不能在渲染失败调用栈内同步释放 renderer，投递到拥有线程的下一次队列机会。
        var scheduled = _composition.TryPostOwnerThread(() => RecoverIconRenderer(sender as CompositionPngRenderer));
        if (!scheduled)
        {
            _iconRecoveryPending = false;
            _log?.Write(LogLevel.Warning, Name, "无法排队图标 renderer 重建；保持 glyph，不重试。");
        }
    }

    private void RecoverIconRenderer(CompositionPngRenderer? failedRenderer)
    {
        _iconRecoveryPending = false;
        if (_stopped || _disposed || _composition is null || _visuals is null)
        {
            return;
        }

        if (!ReferenceEquals(_iconRenderer, failedRenderer))
        {
            // 另一个恢复已经完成，旧通知直接丢弃。
            return;
        }

        _iconRecoveryAttempts++;
        try
        {
            // 先释放所有节点并显示 glyph，再释放旧 renderer；顺序与正常关闭一致。
            _visuals.ReleaseIconNodesForRecovery();
            failedRenderer?.DeviceLost -= OnIconRendererDeviceLost;
            _iconRenderer = null;
            _composition.ReleaseIconRenderer();

            var replacement = _composition.CreateIconRenderer();
            replacement.DeviceLost += OnIconRendererDeviceLost;
            _iconRenderer = replacement;
            _iconRecoveryFailed = false;
            _visuals.ReplaceRenderer(replacement);
            _log?.Write(
                LogLevel.Information,
                Name,
                $"图标 renderer 已重建，新代次 {replacement.Generation}；重新请求当前 PNG 缓存。");
        }
        catch (Exception exception)
        {
            _iconRecoveryFailed = true;
            _iconRenderer = null;
            _visuals.ReleaseIconNodesForRecovery();
            _log?.Write(
                LogLevel.Error,
                Name,
                $"图标 renderer 重建失败，保持 glyph，不无限重试：0x{exception.HResult:X8} {exception.Message}");
        }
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
            _controller.TargetsChanged -= OnJellyTargetsChanged;
            _controller.Dispose();
            _controller = null;
        }

        _waveRegionRetractVersions.Clear();
        _waveRegionIndices.Clear();

        if (_state is not null)
        {
            _state.HoverChanged -= OnHoverChanged;
            _state.ItemInvoked -= OnItemInvoked;
            _state.ContextMenuRequested -= OnContextMenuRequested;
            _state = null;
        }

        _visuals?.Dispose();
        _visuals = null;

        _iconRenderer?.DeviceLost -= OnIconRendererDeviceLost;
        _iconRenderer = null;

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
            _window.Window.MessageTrace -= OnWindowMessageTrace;
            _window.DpiChanged -= OnWindowDpiChanged;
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

    private void OnJellyTargetsChanged() => SyncWaveWindowRegion();

    /// <summary>
    /// 根据整场 Jelly 目标同步需要冒出条体顶边的项目集合。这里使用实际目标 ScaleY 判断
    /// “可见顶边是否越过 PanelTop”，但并集矩形仍按峰值 1.3×/1.35× 加抗锯齿余量计算。
    /// 只有集合变化才调用 SetWindowRgn，同一 hover cell 内水平移动不会触发 GDI。
    /// 退出集合的成员保留 JellyReturn+60ms 的收回延迟，避免回落动画被裁。
    /// </summary>
    private void SyncWaveWindowRegion()
    {
        var controller = _controller;
        var window = _window;
        var layout = _layout;
        if (controller is null || window is null || layout is null || _stopped)
        {
            return;
        }

        var targets = controller.CurrentTargets;
        var desired = new HashSet<int>();
        for (var index = 0; index < targets.Length; index++)
        {
            var bounds = layout.ItemBounds(index);
            var visibleTop = bounds.Bottom - (bounds.Height * targets[index].ScaleY);
            if (visibleTop < layout.PanelTop)
            {
                desired.Add(index);
            }
        }

        var changed = false;
        foreach (var index in desired)
        {
            // 重新进入集合时取消尚未执行的收回，防止旧版本回调把新区域移除。
            _waveRegionRetractVersions.Remove(index);
            if (_waveRegionIndices.Add(index))
            {
                changed = true;
            }
        }

        foreach (var index in _waveRegionIndices.ToArray())
        {
            if (desired.Contains(index) || _waveRegionRetractVersions.ContainsKey(index))
            {
                continue;
            }

            var version = 1;
            _waveRegionRetractVersions[index] = version;
            ScheduleWaveRegionRetract(index, version);
        }

        if (changed)
        {
            ApplyWaveWindowRegion();
        }
    }

    private void ScheduleWaveRegionRetract(int index, int version)
    {
        var delay = _options.Animation.JellyReturn + TimeSpan.FromMilliseconds(60);
        _ = RetractWaveWindowRegionAsync(index, version, delay);
    }

    private async Task RetractWaveWindowRegionAsync(int index, int version, TimeSpan delay)
    {
        await Task.Delay(delay).ConfigureAwait(false);
        var composition = _composition;
        if (composition is null || _window is null || _stopped)
        {
            return;
        }

        if (!composition.TryPostOwnerThread(() =>
            {
                if (_stopped
                    || !_waveRegionRetractVersions.TryGetValue(index, out var activeVersion)
                    || activeVersion != version)
                {
                    return;
                }

                _waveRegionRetractVersions.Remove(index);
                if (_waveRegionIndices.Remove(index))
                {
                    ApplyWaveWindowRegion();
                }
            }))
        {
            _log?.Write(LogLevel.Warning, Name, "无法排队收回 wave 窗口区域。");
        }
    }

    private void ClearWaveWindowRegion()
    {
        var window = _window;
        if (window is null || _stopped)
        {
            return;
        }

        _waveRegionRetractVersions.Clear();
        if (_waveRegionIndices.Count == 0)
        {
            return;
        }

        _waveRegionIndices.Clear();
        ApplyWaveWindowRegion();
    }

    private void ApplyWaveWindowRegion()
    {
        var window = _window;
        if (window is null)
        {
            return;
        }

        if (!window.SetHoverRegionIndices(_waveRegionIndices))
        {
            _log?.Write(LogLevel.Warning, Name, "设置 Dock 窗口区域失败；透明头部可能拦截输入。");
        }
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
