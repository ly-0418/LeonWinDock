using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Windowing;

namespace LeonWinDock.Dock;

/// <summary>Dock 接入哪些输入来源。</summary>
internal enum DockInputMode
{
    /// <summary>只接入合成内容区的指针源。桥接窗口下真实鼠标的唯一来源，也是默认值。</summary>
    IslandPointer = 0,

    /// <summary>同时接入窗口消息适配器，供测试通过 PostMessage 注入输入。</summary>
    IslandPointerAndWindowMessages,
}

/// <summary>
/// 按键归属：内容区的抬起事件不能可靠指出松开的是哪个键，因此在按下时记录。
/// 它只描述按键，不含悬停、按下项目或拖动状态。
/// </summary>
internal struct DockButtonTracker
{
    public bool LeftDown;

    public bool RightDown;
}

/// <summary>
/// 按键归属的共享容器：启动阶段窗口消息回退先看到按下、内容区指针源接管后看到抬起时，
/// 两条路径必须读写同一份按键状态，否则右键抬起会被当作左键抬起（菜单不会出现，右键状态还会滞留）。
/// 只在窗口拥有线程上读写；离开或捕获丢失时清空，与交互状态机的复位保持一致。
/// </summary>
internal sealed class DockButtonTrackerHolder
{
    public DockButtonTracker Buttons;
}

/// <summary>
/// 合成内容区指针适配器：把 <see cref="CompositionHost.PointerInput"/> 换算为规范化事件，送给交互控制器。
/// <para>
/// 窗口与合成桥接后，真实鼠标只进入内容区的 InputPointerSource，因此这是真实输入的权威来源。
/// 适配器不保存悬停或拖动状态，换算规则全部在 <see cref="Translate"/> 里，是不依赖窗口的纯函数。
/// </para>
/// </summary>
internal sealed class IslandPointerAdapter : IDisposable
{
    private readonly CompositionHost _composition;
    private readonly Action<DockPointerEvent> _process;
    private readonly DockButtonTrackerHolder _buttons;
    private bool _disposed;

    /// <param name="composition">已绑定窗口的合成宿主；它在绑定时已订阅内容区指针源。</param>
    /// <param name="controller">接收规范化事件的交互控制器。</param>
    public IslandPointerAdapter(CompositionHost composition, DockInteractionController controller)
        : this(composition, controller, value => controller.Process(value), null)
    {
    }

    /// <summary>
    /// 允许调用方在控制器之前插入启动阶段的输入路径切换（见 <see cref="DockInputCoordinator"/>）。
    /// 适配器只做换算，不决定路由；传入共享按键容器时，窗口消息回退与内容区指针源看到同一份按键状态。
    /// </summary>
    internal IslandPointerAdapter(
        CompositionHost composition,
        DockInteractionController controller,
        Action<DockPointerEvent> process,
        DockButtonTrackerHolder? buttons)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(process);
        _composition = composition;
        _process = process;
        _buttons = buttons ?? new DockButtonTrackerHolder();
        composition.PointerInput += OnPointerInput;
    }

    private void OnPointerInput(object? sender, IslandPointerEventArgs e)
    {
        var buttons = _buttons.Buttons;
        var input = Translate(e.Kind, e.X, e.Y, e.IsLeftButtonPressed, e.IsRightButtonPressed, ref buttons);
        _buttons.Buttons = buttons;
        if (input is { } value)
        {
            _process(value);
        }
    }

    /// <summary>
    /// 把内容区指针事件换算为规范化事件。坐标已经是内容区 DIP，与面板坐标空间相同，不需要换算。
    /// 没有对应动作时返回 null。
    /// </summary>
    internal static DockPointerEvent? Translate(
        PointerInputKind kind,
        float x,
        float y,
        bool isLeftButtonPressed,
        bool isRightButtonPressed,
        ref DockButtonTracker buttons)
    {
        switch (kind)
        {
            case PointerInputKind.Entered:
                return DockPointerEvent.At(DockPointerAction.Enter, x, y, DockPointerOrigin.IslandPointerSource);

            case PointerInputKind.Moved:
                return DockPointerEvent.At(DockPointerAction.Move, x, y, DockPointerOrigin.IslandPointerSource);

            case PointerInputKind.Exited:
                // 离开会让状态机复位（按下与右键全部取消），按键归属也一并清空，
                // 否则残留的右键状态会把之后的一次左键抬起误判为右键。
                buttons = default;
                return DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource);

            case PointerInputKind.Pressed:
                // 只按右键时记为右键按下；左键参与时按左键处理。
                if (isRightButtonPressed && !isLeftButtonPressed)
                {
                    buttons.RightDown = true;
                    return DockPointerEvent.At(DockPointerAction.RightPress, x, y, DockPointerOrigin.IslandPointerSource);
                }

                buttons.LeftDown = true;
                return DockPointerEvent.At(DockPointerAction.LeftPress, x, y, DockPointerOrigin.IslandPointerSource);

            case PointerInputKind.Released:
                // 两键同时按下时，以事件里已经松开的键为准。
                if (buttons.RightDown && (!buttons.LeftDown || !isRightButtonPressed))
                {
                    buttons.RightDown = false;
                    return DockPointerEvent.At(DockPointerAction.RightRelease, x, y, DockPointerOrigin.IslandPointerSource);
                }

                buttons.LeftDown = false;
                return DockPointerEvent.At(DockPointerAction.LeftRelease, x, y, DockPointerOrigin.IslandPointerSource);

            case PointerInputKind.CaptureLost:
                buttons = default;
                return DockPointerEvent.WithoutPosition(DockPointerAction.CaptureLost, DockPointerOrigin.IslandPointerSource);

            default:
                return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _composition.PointerInput -= OnPointerInput;
    }
}

/// <summary>
/// Win32 窗口消息适配器：把 WM_MOUSE* 消息换算为规范化事件，送给同一个交互控制器。
/// <para>
/// 只在显式要求时接入：用于没有桥接的窗口，或测试通过 PostMessage 注入输入。
/// 桥接窗口的真实鼠标不经过窗口消息，因此默认不接入，避免同一次移动被两条路径各处理一遍。
/// </para>
/// </summary>
internal sealed class WindowMessagePointerAdapter : IDisposable
{
    private readonly NativeWindow _window;
    private float _scale;
    private readonly Action<DockPointerEvent> _process;
    private readonly DockButtonTrackerHolder _buttons;

    /// <param name="window">承载 Dock 的原生窗口。</param>
    /// <param name="scale">窗口的 DPI 缩放系数，用于把客户区像素坐标换算为 DIP。</param>
    /// <param name="controller">接收规范化事件的交互控制器。</param>
    public WindowMessagePointerAdapter(NativeWindow window, float scale, DockInteractionController controller)
        : this(window, scale, value => controller.Process(value), null)
    {
    }

    /// <summary>
    /// 允许调用方在控制器之前插入启动阶段的输入路径切换（见 <see cref="DockInputCoordinator"/>）。
    /// 适配器只做解码与换算，不决定路由；传入共享按键容器时，内容区指针源能看到回退期按下的键。
    /// </summary>
    internal WindowMessagePointerAdapter(
        NativeWindow window,
        float scale,
        Action<DockPointerEvent> process,
        DockButtonTrackerHolder? buttons)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(process);
        if (!float.IsFinite(scale) || scale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "DPI 缩放系数必须是正数。");
        }

        _window = window;
        _scale = scale;
        _process = process;
        _buttons = buttons ?? new DockButtonTrackerHolder();
        window.MessageInterceptor = HandleMessage;
    }

    private nint? HandleMessage(uint message, nint wParam, nint lParam)
    {
        if (!WindowMouseMessage.TryDecode(message, lParam, out var kind, out var point))
        {
            return null;
        }

        if (kind == MouseMessageKind.Move)
        {
            // 鼠标跟踪在离开时自动结束，每次移动后重新登记，才能持续收到离开通知。
            _window.TrackMouseLeave();
        }
        else if (kind == MouseMessageKind.Leave && !IsCursorOutsideWindow())
        {
            // 按真实光标位置判断：光标仍在窗口内说明是迟到的离开通知，不清除悬停。
            return null;
        }

        ApplyButtonState(kind, _buttons);
        _process(Translate(kind, point.X, point.Y, _scale));

        // 按键消息已处理，不再交给默认窗口过程（避免它再生成 WM_CONTEXTMENU 等派生消息）。
        return kind is MouseMessageKind.Move or MouseMessageKind.Leave ? null : 0;
    }

    /// <summary>DPI 变化时更新客户区像素到 DIP 的换算系数。</summary>
    internal void UpdateScale(float scale)
    {
        if (!float.IsFinite(scale) || scale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "DPI 缩放系数必须是正数。");
        }

        _scale = scale;
    }

    /// <summary>
    /// 窗口消息直接指出了按下的键，把归属写入共享容器，供内容区指针源在接管后继续使用。
    /// 离开时状态机已复位，归属同样清空。
    /// </summary>
    internal static void ApplyButtonState(MouseMessageKind kind, DockButtonTrackerHolder buttons)
    {
        ArgumentNullException.ThrowIfNull(buttons);

        switch (kind)
        {
            case MouseMessageKind.LeftButtonDown:
                buttons.Buttons.LeftDown = true;
                break;

            case MouseMessageKind.LeftButtonUp:
                buttons.Buttons.LeftDown = false;
                break;

            case MouseMessageKind.RightButtonDown:
                buttons.Buttons.RightDown = true;
                break;

            case MouseMessageKind.RightButtonUp:
                buttons.Buttons.RightDown = false;
                break;

            case MouseMessageKind.Leave:
                buttons.Buttons = default;
                break;
        }
    }

    /// <summary>
    /// 把一条已解码的鼠标消息换算为规范化事件：客户区像素坐标除以窗口 DPI 缩放得到面板 DIP。
    /// 离开消息没有坐标。
    /// </summary>
    internal static DockPointerEvent Translate(MouseMessageKind kind, int x, int y, float scale)
    {
        return kind switch
        {
            MouseMessageKind.Move => DockPointerEvent.At(DockPointerAction.Move, x / scale, y / scale, DockPointerOrigin.WindowMessage),
            MouseMessageKind.Leave => DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.WindowMessage),
            MouseMessageKind.LeftButtonDown => DockPointerEvent.At(DockPointerAction.LeftPress, x / scale, y / scale, DockPointerOrigin.WindowMessage),
            MouseMessageKind.LeftButtonUp => DockPointerEvent.At(DockPointerAction.LeftRelease, x / scale, y / scale, DockPointerOrigin.WindowMessage),
            MouseMessageKind.RightButtonDown => DockPointerEvent.At(DockPointerAction.RightPress, x / scale, y / scale, DockPointerOrigin.WindowMessage),
            MouseMessageKind.RightButtonUp => DockPointerEvent.At(DockPointerAction.RightRelease, x / scale, y / scale, DockPointerOrigin.WindowMessage),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知的鼠标消息类型。"),
        };
    }

    private bool IsCursorOutsideWindow()
    {
        if (!_window.TryGetCursorPosition(out var x, out var y))
        {
            return true;
        }

        var client = _window.ClientSize;
        return x < 0 || y < 0 || x >= client.Width || y >= client.Height;
    }

    public void Dispose()
    {
        // 窗口可能已经销毁；仍从窗口上摘掉拦截器，避免宿主继续回调已释放的对象。
        if (_window.IsCreated)
        {
            _window.MessageInterceptor = null;
        }
    }
}
