namespace LeonWinDock.Dock;

/// <summary>
/// 规范化后的指针动作。任何输入来源都必须先换算成这组动作，再交给
/// <see cref="DockInteractionState.Process"/>；适配器不得自行维护悬停、按下或拖动状态。
/// </summary>
public enum DockPointerAction
{
    /// <summary>指针进入面板。</summary>
    Enter,

    /// <summary>指针在面板内移动。</summary>
    Move,

    /// <summary>指针离开面板。</summary>
    Leave,

    /// <summary>左键按下。</summary>
    LeftPress,

    /// <summary>左键抬起。</summary>
    LeftRelease,

    /// <summary>右键按下。</summary>
    RightPress,

    /// <summary>右键抬起。</summary>
    RightRelease,

    /// <summary>指针捕获丢失：按下期间系统把该指针路由给了其他输入目标。</summary>
    CaptureLost,
}

/// <summary>输入来源。只用于区分与诊断，不参与状态判定：同一动作无论来自哪里，状态机的结果都相同。</summary>
public enum DockPointerOrigin
{
    /// <summary>
    /// 合成内容区的 InputPointerSource。窗口与合成桥接后，真实鼠标（包括自动化用 SendInput 注入的真实输入）
    /// 只进入这里，因此它是真实输入的权威来源。前提是桥接连接已经稳定：连接后约 180～230 ms 内输入通道尚未生效，
    /// 那段时间的输入走 <see cref="WindowMessage"/>（阶段三点一实测）。
    /// </summary>
    IslandPointerSource,

    /// <summary>
    /// Win32 窗口消息。由测试用 PostMessage 注入，或在没有桥接的窗口上承载真实鼠标。
    /// 桥接窗口上只有一个例外：连接后约 180～230 ms 的输入空窗内，真实鼠标输入会以窗口消息到达窗口消息过程。
    /// 默认输入模式不订阅这条路径，所以这段时间到达的真实输入不会被处理。
    /// </summary>
    WindowMessage,

    /// <summary>合成测试输入：直接构造事件送入交互控制器，不经过任何系统输入通道。</summary>
    Synthetic,
}

/// <summary>
/// 规范化后的指针输入事件。
/// <para>
/// 坐标空间：X、Y 以面板左上角为原点，单位是 DIP。面板与合成内容区、窗口客户区原点重合，
/// 因此内容区坐标可直接使用，窗口客户区像素坐标除以窗口 DPI 缩放即得到该坐标。
/// 没有坐标的动作（离开、捕获丢失）使用 <see cref="float.NaN"/>。
/// </para>
/// </summary>
public readonly record struct DockPointerEvent
{
    private DockPointerEvent(DockPointerAction action, float x, float y, DockPointerOrigin origin)
    {
        Action = action;
        X = x;
        Y = y;
        Origin = origin;
        HitIndex = -1;
    }

    /// <summary>动作。</summary>
    public DockPointerAction Action { get; }

    /// <summary>水平坐标，DIP；无坐标时为 NaN。</summary>
    public float X { get; }

    /// <summary>垂直坐标，DIP；无坐标时为 NaN。</summary>
    public float Y { get; }

    /// <summary>输入来源。</summary>
    public DockPointerOrigin Origin { get; }

    /// <summary>
    /// 按当前布局对 X、Y 做命中测试得到的项目下标，未命中或无坐标时为 -1。
    /// 由交互控制器统一填写，适配器不自行命中测试。
    /// </summary>
    public int HitIndex { get; init; }

    /// <summary>创建带坐标的事件。</summary>
    public static DockPointerEvent At(DockPointerAction action, float x, float y, DockPointerOrigin origin)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), "指针事件的坐标必须是有限值。");
        }

        return new DockPointerEvent(action, x, y, origin);
    }

    /// <summary>创建没有坐标的事件（离开、捕获丢失）。</summary>
    public static DockPointerEvent WithoutPosition(DockPointerAction action, DockPointerOrigin origin)
    {
        return new DockPointerEvent(action, float.NaN, float.NaN, origin);
    }

    /// <summary>是否携带坐标。</summary>
    public bool HasPosition => float.IsFinite(X) && float.IsFinite(Y);
}
