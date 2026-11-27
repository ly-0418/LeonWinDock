using System.Runtime.InteropServices;

namespace LeonWinDock.Platform.Windows.Interop;

/// <summary>显示器、DPI 感知与鼠标跟踪相关的 Win32 封装。</summary>
internal static partial class NativeMethods
{
    private const string ShCore = "shcore.dll";

    /// <summary>DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 的伪句柄值。</summary>
    internal static readonly nint PerMonitorV2Context = new(-4);

    /// <summary>DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE 的伪句柄值。</summary>
    internal static readonly nint PerMonitorV1Context = new(-3);

    /// <summary>DPI_AWARENESS_CONTEXT_SYSTEM_AWARE 的伪句柄值。</summary>
    internal static readonly nint SystemAwareContext = new(-2);

    /// <summary>DPI_AWARENESS_CONTEXT_UNAWARE 的伪句柄值。</summary>
    internal static readonly nint UnawareContext = new(-1);

    /// <summary>设置进程的 DPI 感知上下文。进程 DPI 感知一旦确定（清单或已有窗口）即失败，调用方按失败处理即可。</summary>
    [LibraryImport(User32, EntryPoint = "SetProcessDpiAwarenessContext", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetProcessDpiAwarenessContext(nint dpiContext);

    /// <summary>读取窗口的 DPI 感知上下文；窗口无效时返回 0。</summary>
    [LibraryImport(User32, EntryPoint = "GetWindowDpiAwarenessContext")]
    internal static partial nint GetWindowDpiAwarenessContext(nint window);

    /// <summary>比较两个 DPI 感知上下文是否等价；用于区分同属“每显示器”的 V1/V2。</summary>
    [LibraryImport(User32, EntryPoint = "AreDpiAwarenessContextsEqual")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AreDpiAwarenessContextsEqual(nint context1, nint context2);

    /// <summary>读取窗口当前 DPI；窗口无效时返回 0。</summary>
    [LibraryImport(User32, EntryPoint = "GetDpiForWindow")]
    internal static partial uint GetDpiForWindow(nint window);

    /// <summary>读取系统 DPI。</summary>
    [LibraryImport(User32, EntryPoint = "GetDpiForSystem")]
    internal static partial uint GetDpiForSystem();

    /// <summary>读取当前线程的 DPI 感知上下文。</summary>
    [LibraryImport(User32, EntryPoint = "GetThreadDpiAwarenessContext")]
    internal static partial nint GetThreadDpiAwarenessContext();

    /// <summary>把 DPI 感知上下文换算为级别：0 不感知、1 系统级、2 每显示器。</summary>
    [LibraryImport(User32, EntryPoint = "GetAwarenessFromDpiAwarenessContext")]
    internal static partial int GetAwarenessFromDpiAwarenessContext(nint dpiContext);

    /// <summary>返回包含指定点的显示器句柄；按 flags 回退到主显示器。</summary>
    [LibraryImport(User32, EntryPoint = "MonitorFromPoint")]
    internal static partial nint MonitorFromPoint(Point point, uint flags);

    /// <summary>读取显示器的范围与工作区。</summary>
    [LibraryImport(User32, EntryPoint = "GetMonitorInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo monitorInfo);

    /// <summary>读取显示器 DPI。返回值为 HRESULT，0 表示成功。</summary>
    [LibraryImport(ShCore, EntryPoint = "GetDpiForMonitor")]
    internal static partial int GetDpiForMonitor(nint monitor, int dpiType, out uint dpiX, out uint dpiY);

    /// <summary>登记鼠标跟踪；鼠标离开指定窗口时系统投递 WM_MOUSELEAVE。</summary>
    [LibraryImport(User32, EntryPoint = "TrackMouseEvent")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool TrackMouseEvent(ref TrackMouseEventStruct trackEvent);

    /// <summary>读取光标的屏幕坐标（物理像素）。</summary>
    [LibraryImport(User32, EntryPoint = "GetCursorPos")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetCursorPos(out Point point);

    /// <summary>把屏幕坐标换算为窗口客户区坐标。</summary>
    [LibraryImport(User32, EntryPoint = "ScreenToClient")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ScreenToClient(nint window, ref Point point);
}
