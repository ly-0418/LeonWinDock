using System.Runtime.InteropServices;

namespace LeonWinDock.Platform.Windows.Interop;

/// <summary>窗口消息与句柄相关常量。</summary>
internal static class Win32Constants
{
    internal const int CwUsedefault = unchecked((int)0x80000000);

    internal const uint WmNull = 0x0000;
    internal const uint WmCreate = 0x0001;
    internal const uint WmDestroy = 0x0002;
    internal const uint WmSize = 0x0005;
    internal const uint WmClose = 0x0010;
    internal const uint WmQuit = 0x0012;
    internal const uint WmNcCreate = 0x0081;
    internal const uint WmNcDestroy = 0x0082;
    internal const uint WmMouseMove = 0x0200;
    internal const uint WmLButtonDown = 0x0201;
    internal const uint WmLButtonUp = 0x0202;
    internal const uint WmRButtonDown = 0x0204;
    internal const uint WmRButtonUp = 0x0205;
    internal const uint WmMouseLeave = 0x02A3;
    internal const uint WmSettingChange = 0x001A;
    internal const uint WmDisplayChange = 0x007E;
    internal const uint WmDpiChanged = 0x02E0;
    internal const uint WmDpiChangedBeforeParent = 0x02E2;
    internal const uint WmDpiChangedAfterParent = 0x02E3;

    internal const int GwlStyle = -16;
    internal const int GwlUserData = -21;
    internal const int GwlExStyle = -20;
    internal const int GwlWndProc = -4;

    internal const int WhCallWndProc = 4;

    /// <summary>CombineRgn：合并两个区域。</summary>
    internal const int RgnOr = 2;

    internal const int SwHide = 0;
    internal const int SwShow = 5;

    internal const uint SwpNoZOrder = 0x0004;
    internal const uint SwpNoActivate = 0x0010;

    /// <summary>TrackMouseEvent：鼠标离开窗口时投递 WM_MOUSELEAVE。</summary>
    internal const uint TmeLeave = 0x00000002;

    internal const int ColorWindow = 5;
    internal const nint ArrowCursor = 32512;

    internal const uint WsOverlapped = 0x00000000;
    internal const uint WsCaption = 0x00C00000;
    internal const uint WsSysMenu = 0x00080000;
    internal const uint WsThickFrame = 0x00040000;
    internal const uint WsMinimizeBox = 0x00020000;
    internal const uint WsMaximizeBox = 0x00010000;
    internal const uint WsVisible = 0x10000000;
    internal const uint WsPopup = 0x80000000;
}

/// <summary>窗口基础样式。</summary>
[Flags]
public enum WindowStyle : uint
{
    Overlapped = Win32Constants.WsOverlapped,
    Caption = Win32Constants.WsCaption,
    SysMenu = Win32Constants.WsSysMenu,
    ThickFrame = Win32Constants.WsThickFrame,
    MinimizeBox = Win32Constants.WsMinimizeBox,
    MaximizeBox = Win32Constants.WsMaximizeBox,
    Popup = Win32Constants.WsPopup,
    OverlappedWindow = Caption | SysMenu | ThickFrame | MinimizeBox | MaximizeBox,
}

/// <summary>扩展窗口样式。只收录本项目用到的公开取值。</summary>
[Flags]
public enum ExtendedWindowStyle : uint
{
    /// <summary>无扩展样式。</summary>
    None = 0,

    /// <summary>WS_EX_TOPMOST：位于非置顶窗口之上。</summary>
    TopMost = 0x00000008,

    /// <summary>WS_EX_TRANSPARENT：窗口整体点击穿透。</summary>
    Transparent = 0x00000020,

    /// <summary>WS_EX_TOOLWINDOW：不出现在任务栏和 Alt+Tab 列表中。</summary>
    ToolWindow = 0x00000080,

    /// <summary>WS_EX_NOREDIRECTIONBITMAP：窗口不分配重定向表面，未绘制区域保持透明。</summary>
    NoRedirectionBitmap = 0x00200000,

    /// <summary>WS_EX_NOACTIVATE：鼠标点击不激活窗口、不抢占前台焦点。</summary>
    NoActivate = 0x08000000,
}

/// <summary>注册窗口类所需的 WNDCLASSEX 结构。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct WndClassEx
{
    public uint CbSize;
    public uint Style;
    public nint LpfnWndProc;
    public int CbClsExtra;
    public int CbWndExtra;
    public nint HInstance;
    public nint HIcon;
    public nint HCursor;
    public nint HbrBackground;
    public nint LpszMenuName;
    public nint LpszClassName;
    public nint HIconSm;
}

/// <summary>窗口创建时传入的 CREATESTRUCTW。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CreateStructW
{
    public nint LpCreateParams;
    public nint HInstance;
    public nint HMenu;
    public nint HwndParent;
    public int Cy;
    public int Cx;
    public int Y;
    public int X;
    public int Style;
    public nint LpszName;
    public nint LpszClass;
    public uint DwExStyle;
}

/// <summary>消息结构。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Msg
{
    public nint Hwnd;
    public uint Message;
    public nint WParam;
    public nint LParam;
    public uint Time;
    public Point Point;
}

/// <summary>点结构。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Point
{
    public int X;
    public int Y;
}

/// <summary>矩形结构。</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeRect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
}

/// <summary>WH_CALLWNDPROC 钩子的消息结构（CWPSTRUCT）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CallWndProcStruct
{
    public nint LParam;
    public nint WParam;
    public uint Message;
    public nint Hwnd;
}

/// <summary>显示器信息（MONITORINFO）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MonitorInfo
{
    public int CbSize;
    public NativeRect RcMonitor;
    public NativeRect RcWork;
    public uint DwFlags;
}

/// <summary>鼠标跟踪请求（TRACKMOUSEEVENT）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TrackMouseEventStruct
{
    public int CbSize;
    public uint DwFlags;
    public nint HwndTrack;
    public uint DwHoverTime;
}

/// <summary>窗口过程签名。</summary>
internal delegate nint WindowProcCallback(nint hWnd, uint message, nint wParam, nint lParam);
