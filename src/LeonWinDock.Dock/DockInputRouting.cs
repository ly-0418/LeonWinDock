using System.Diagnostics;
using LeonWinDock.Core.Diagnostics;
using LeonWinDock.Platform.Windows.Windowing;

namespace LeonWinDock.Dock;

/// <summary>
/// Dock 启动阶段的输入路径阶段。
/// <para>
/// 阶段三点一实测：窗口与合成桥接之后约 180～240 ms 内，真实鼠标输入仍以普通窗口消息到达窗口过程，
/// 内容区指针源收不到事件。为了让 Dock 一出现就能响应鼠标，并保证任意时刻只有一个路径在处理输入，
/// 启动阶段按下面的阶段切换。
/// </para>
/// </summary>
public enum DockInputPhase
{
    /// <summary>只使用内容区指针源。正常运行状态，也是启动完成后的状态。</summary>
    IslandOnly = 0,

    /// <summary>窗口消息临时回退已启用，正在等待内容区指针源的首个事件。</summary>
    StartupFallback = 1,

    /// <summary>
    /// 等待内容区指针源超时：窗口消息回退继续作为唯一处理路径，内容区指针源只保留作就绪探测。
    /// 只有内容区指针源真的到达事件时才会离开这个阶段。
    /// </summary>
    FallbackHeld = 2,
}

/// <summary>
/// 启动阶段输入路径的纯状态机：只决定“窗口消息回退是否安装、首个内容区事件是否构成切换”，
/// 不持有窗口、控制器或定时器，因此可以在没有桌面的测试中直接验证。
/// 交互状态机仍然是 <see cref="DockInteractionState"/>，这里不保存任何悬停或按键状态。
/// </summary>
internal sealed class DockInputRoutingState
{
    private DockInputPhase _phase = DockInputPhase.IslandOnly;
    private bool _islandInputObserved;

    /// <summary>当前阶段。</summary>
    public DockInputPhase Phase => _phase;

    /// <summary>是否已经收到过内容区指针输入；一旦为 true，之后不再启用窗口消息回退。</summary>
    public bool IslandInputObserved => _islandInputObserved;

    /// <summary>窗口显示时调用。返回 true 表示需要安装窗口消息临时回退。</summary>
    public bool OnWindowShown()
    {
        if (_islandInputObserved || _phase != DockInputPhase.IslandOnly)
        {
            return false;
        }

        _phase = DockInputPhase.StartupFallback;
        return true;
    }

    /// <summary>窗口隐藏时调用。返回 true 表示之前安装过窗口消息回退，调用方需要停用它。</summary>
    public bool OnWindowHidden()
    {
        var wasFallback = _phase != DockInputPhase.IslandOnly;
        _phase = DockInputPhase.IslandOnly;
        return wasFallback;
    }

    /// <summary>
    /// 超时评估：从 <see cref="DockInputPhase.StartupFallback"/> 进入
    /// <see cref="DockInputPhase.FallbackHeld"/>，只发生一次。返回 true 表示本次发生了这次转换。
    /// </summary>
    public bool EvaluateTimeout(double elapsedMilliseconds, double timeoutMilliseconds)
    {
        if (_phase != DockInputPhase.StartupFallback || elapsedMilliseconds < timeoutMilliseconds)
        {
            return false;
        }

        _phase = DockInputPhase.FallbackHeld;
        return true;
    }

    /// <summary>
    /// 收到内容区指针输入时调用。首个事件会把阶段切回 <see cref="DockInputPhase.IslandOnly"/>；
    /// 返回 true 表示这是首个事件，调用方应立即停用窗口消息回退。
    /// </summary>
    public bool OnIslandInput()
    {
        var wasFallback = _phase != DockInputPhase.IslandOnly;
        _islandInputObserved = true;
        _phase = DockInputPhase.IslandOnly;
        return wasFallback;
    }

    /// <summary>
    /// 诊断用：不改状态，按已过时间换算出应当对外展示的阶段。
    /// 用于从其他线程读取快照，避免在非拥有线程上改状态。
    /// </summary>
    public DockInputPhase GetDisplayPhase(double elapsedMilliseconds, double timeoutMilliseconds)
    {
        if (_phase == DockInputPhase.StartupFallback && elapsedMilliseconds >= timeoutMilliseconds)
        {
            return DockInputPhase.FallbackHeld;
        }

        return _phase;
    }
}

/// <summary>
/// 启动阶段输入路径的实际接线：安装与停用窗口消息临时回退，并把内容区事件交给同一个
/// <see cref="DockInteractionController"/>。
/// <para>
/// 任意时刻只有一个路径在处理输入：回退阶段由窗口消息处理；首个内容区事件到达时先停用回退、再处理该事件；
/// 超时后窗口消息仍是唯一处理路径，内容区指针源只作为就绪探测，不处理事件（首个事件仍会立即触发切换）。
/// 只在 Dock 拥有线程上调用。
/// </para>
/// </summary>
internal sealed class DockInputCoordinator : IDisposable
{
    /// <summary>
    /// 等待内容区指针输入的时限。阶段三点一实测空窗为 180～240 ms，这里取约 4 倍余量；
    /// 超时不是“放弃输入”，而是把回退标记为长期策略并记录，见 <see cref="DockInputPhase.FallbackHeld"/>。
    /// </summary>
    internal const double StartupFallbackTimeoutMilliseconds = 1000;

    private readonly DockInteractionController _controller;
    private readonly NativeWindow _window;
    private float _scale;
    private readonly ILogSink? _log;
    private readonly DockInputRoutingState _state = new();
    private readonly DockButtonTrackerHolder _buttons = new();
    private readonly Stopwatch _sinceShown = new();
    private WindowMessagePointerAdapter? _windowFallback;
    private bool _disposed;

    public DockInputCoordinator(
        DockInteractionController controller,
        NativeWindow window,
        float scale,
        ILogSink? log)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(window);
        _controller = controller;
        _window = window;
        _scale = scale;
        _log = log;
    }

    /// <summary>对外展示的阶段（按已过时间换算，不改状态）。</summary>
    public DockInputPhase Phase => _state.GetDisplayPhase(ElapsedMilliseconds, StartupFallbackTimeoutMilliseconds);

    /// <summary>窗口消息临时回退当前是否处于安装状态。</summary>
    public bool IsWindowFallbackActive => _windowFallback is not null;

    /// <summary>是否已经收到过内容区指针输入。</summary>
    public bool IslandInputObserved => _state.IslandInputObserved;

    /// <summary>
    /// 两条输入路径共享的按键归属。<see cref="DockModule"/> 把它交给内容区适配器，
    /// 使回退期按下的键在接管后仍能被正确抬起（尤其是右键菜单）。
    /// </summary>
    internal DockButtonTrackerHolder ButtonState => _buttons;

    /// <summary>窗口显示后经过的毫秒数；未显示或已经切换后停止累计。</summary>
    public double ElapsedMilliseconds => _sinceShown.IsRunning ? _sinceShown.Elapsed.TotalMilliseconds : 0;

    /// <summary>DPI 变化时同步窗口消息回退的像素换算；内容区指针源使用 DIP，不需要更新。</summary>
    public void UpdateScale(float scale)
    {
        if (!float.IsFinite(scale) || scale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "DPI 缩放系数必须是正数。");
        }

        _scale = scale;
        _windowFallback?.UpdateScale(scale);
    }

    /// <summary>窗口显示后调用：在确认内容区输入可用之前，先安装窗口消息临时回退。</summary>
    public void OnWindowShown()
    {
        if (_disposed || !_state.OnWindowShown())
        {
            return;
        }

        _sinceShown.Restart();
        _windowFallback = new WindowMessagePointerAdapter(_window, _scale, HandleWindowInput, _buttons);
        _log?.Write(
            LogLevel.Information,
            "Dock",
            "内容区指针输入尚未确认，已启用窗口消息临时回退，等待首个内容区指针事件。");
    }

    /// <summary>窗口隐藏后调用：停用窗口消息回退，下次显示时重新评估。</summary>
    public void OnWindowHidden()
    {
        if (_disposed)
        {
            return;
        }

        var wasFallback = _state.OnWindowHidden();
        _sinceShown.Stop();
        _buttons.Buttons = default;
        DetachWindowFallback();
        if (wasFallback)
        {
            _log?.Write(LogLevel.Information, "Dock", "窗口已隐藏，窗口消息临时回退已停用。");
        }
    }

    /// <summary>内容区指针事件入口：首个事件停用回退，随后交给控制器。</summary>
    public void HandleIslandInput(DockPointerEvent input)
    {
        if (_disposed)
        {
            return;
        }

        if (_state.OnIslandInput())
        {
            var elapsed = ElapsedMilliseconds;
            DetachWindowFallback();
            _sinceShown.Stop();
            _log?.Write(
                LogLevel.Information,
                "Dock",
                $"内容区指针输入已接管（窗口显示后约 {elapsed:0} ms），窗口消息临时回退已停用。");
        }

        _controller.Process(input);
    }

    /// <summary>窗口消息事件入口：超时只记录一次，输入始终交给同一个控制器。</summary>
    public void HandleWindowInput(DockPointerEvent input)
    {
        if (_disposed)
        {
            return;
        }

        if (_state.EvaluateTimeout(ElapsedMilliseconds, StartupFallbackTimeoutMilliseconds))
        {
            _log?.Write(
                LogLevel.Warning,
                "Dock",
                $"等待内容区指针输入已超过 {StartupFallbackTimeoutMilliseconds:0} ms，窗口消息回退继续作为唯一处理路径，"
                + "内容区指针源保留作就绪探测。");
        }

        _controller.Process(input);
    }

    private void DetachWindowFallback()
    {
        _windowFallback?.Dispose();
        _windowFallback = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _sinceShown.Stop();
        _buttons.Buttons = default;
        DetachWindowFallback();
    }
}
