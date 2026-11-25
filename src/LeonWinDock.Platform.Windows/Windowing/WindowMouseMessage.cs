using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Windowing;

/// <summary>Dock 等上层模块关心的鼠标消息类型。</summary>
public enum MouseMessageKind
{
    /// <summary>鼠标移动。</summary>
    Move,

    /// <summary>鼠标左键按下。</summary>
    LeftButtonDown,

    /// <summary>鼠标左键抬起。</summary>
    LeftButtonUp,

    /// <summary>鼠标右键按下。</summary>
    RightButtonDown,

    /// <summary>鼠标右键抬起。</summary>
    RightButtonUp,

    /// <summary>鼠标离开窗口（由 TrackMouseEvent 触发）。</summary>
    Leave,
}

/// <summary>客户区坐标点，单位为物理像素。</summary>
public readonly struct MouseMessagePoint(int x, int y)
{
    public int X { get; } = x;

    public int Y { get; } = y;
}

/// <summary>
/// 把 Win32 鼠标消息解码为与窗口过程无关的数据，供上层模块处理交互。
/// 上层模块因此不需要关心消息编号与 lParam 位布局。
/// </summary>
public static class WindowMouseMessage
{
    /// <summary>
    /// 解码鼠标消息。非鼠标消息返回 false；
    /// 鼠标移动与按键消息携带客户区物理像素坐标，离开消息的坐标无意义。
    /// </summary>
    public static bool TryDecode(uint message, nint lParam, out MouseMessageKind kind, out MouseMessagePoint point)
    {
        switch (message)
        {
            case Win32Constants.WmMouseMove:
                kind = MouseMessageKind.Move;
                break;

            case Win32Constants.WmLButtonDown:
                kind = MouseMessageKind.LeftButtonDown;
                break;

            case Win32Constants.WmLButtonUp:
                kind = MouseMessageKind.LeftButtonUp;
                break;

            case Win32Constants.WmRButtonDown:
                kind = MouseMessageKind.RightButtonDown;
                break;

            case Win32Constants.WmRButtonUp:
                kind = MouseMessageKind.RightButtonUp;
                break;

            case Win32Constants.WmMouseLeave:
                kind = MouseMessageKind.Leave;
                point = default;
                return true;

            default:
                kind = default;
                point = default;
                return false;
        }

        var value = lParam.ToInt64();
        point = new MouseMessagePoint((short)(value & 0xFFFF), (short)((value >> 16) & 0xFFFF));
        return true;
    }
}
