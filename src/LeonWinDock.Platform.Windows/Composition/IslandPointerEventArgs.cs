namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>合成内容区（ContentIsland）收到的指针输入种类。</summary>
public enum PointerInputKind
{
    /// <summary>指针进入内容区。</summary>
    Entered,

    /// <summary>指针在内容区内移动。</summary>
    Moved,

    /// <summary>指针离开内容区。</summary>
    Exited,

    /// <summary>指针在内容区内按下。</summary>
    Pressed,

    /// <summary>指针在内容区内抬起。</summary>
    Released,

    /// <summary>指针捕获丢失：按下期间系统把该指针路由给了其他输入目标。</summary>
    CaptureLost,
}

/// <summary>
/// 合成内容区的指针事件参数。坐标原点是内容区左上角，单位是 DIP，
/// 与 <see cref="CompositionVisualNode.SetBounds"/> 使用同一坐标空间，可直接用于命中测试。
/// </summary>
public sealed class IslandPointerEventArgs : EventArgs
{
    internal IslandPointerEventArgs(
        PointerInputKind kind,
        uint pointerId,
        float x,
        float y,
        bool isLeftButtonPressed,
        bool isRightButtonPressed,
        bool isMiddleButtonPressed)
    {
        Kind = kind;
        PointerId = pointerId;
        X = x;
        Y = y;
        IsLeftButtonPressed = isLeftButtonPressed;
        IsRightButtonPressed = isRightButtonPressed;
        IsMiddleButtonPressed = isMiddleButtonPressed;
    }

    /// <summary>输入种类。</summary>
    public PointerInputKind Kind { get; }

    /// <summary>指针标识；鼠标通常固定为 0。</summary>
    public uint PointerId { get; }

    /// <summary>指针位置的水平分量，DIP。</summary>
    public float X { get; }

    /// <summary>指针位置的垂直分量，DIP。</summary>
    public float Y { get; }

    /// <summary>事件发生时左键是否按下。</summary>
    public bool IsLeftButtonPressed { get; }

    /// <summary>事件发生时右键是否按下。</summary>
    public bool IsRightButtonPressed { get; }

    /// <summary>事件发生时中键是否按下。</summary>
    public bool IsMiddleButtonPressed { get; }
}
