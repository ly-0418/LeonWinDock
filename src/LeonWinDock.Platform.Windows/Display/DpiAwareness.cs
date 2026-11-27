using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Display;

/// <summary>进程的 DPI 感知级别，与 Windows 的 DPI_AWARENESS 取值一致。</summary>
public enum DpiAwarenessLevel
{
    /// <summary>不感知：系统对窗口做位图缩放，坐标被虚拟化。</summary>
    Unaware = 0,

    /// <summary>系统级感知：主显示器 DPI 下一比一显示。</summary>
    System = 1,

    /// <summary>每显示器感知：按窗口所在显示器的 DPI 一比一显示。</summary>
    PerMonitor = 2,
}

/// <summary>
/// 进程级 DPI 感知设置。必须在进程创建任何窗口之前调用一次；
/// 设置只影响当前进程，不修改系统显示设置。进程 DPI 感知一旦确定便无法更改。
/// </summary>
public static class DpiAwareness
{
    private static int _attempted;
    private static bool _lastRequestSucceeded;

    /// <summary>
    /// 最近一次 <see cref="TryEnablePerMonitorV2"/> 的 API 返回值。
    /// false 不代表上下文一定错误：应用清单可能已提前设定 PMv2，系统会拒绝再次设置。
    /// </summary>
    public static bool LastRequestSucceeded => _lastRequestSucceeded;

    /// <summary>
    /// 尝试把当前进程设为 Per-Monitor V2，返回设置后实际生效的级别。
    /// 若已由应用清单设置、或进程已经创建过窗口，系统会拒绝更改，此时沿用现有级别，不抛异常。
    /// </summary>
    public static DpiAwarenessLevel TryEnablePerMonitorV2()
    {
        if (Interlocked.Exchange(ref _attempted, 1) == 0
            && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 15063))
        {
            _lastRequestSucceeded = NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.PerMonitorV2Context);
        }

        return GetCurrent();
    }

    /// <summary>
    /// 读取当前线程的 DPI 感知上下文名称。
    /// <see cref="GetCurrent"/> 的 <see cref="DpiAwarenessLevel"/> 无法区分 PMv1 与 PMv2；
    /// 本方法用 <c>AreDpiAwarenessContextsEqual</c> 做精确比较，供启动诊断和守护测试使用。
    /// </summary>
    public static string DescribeCurrentContext()
        => DescribeContext(NativeMethods.GetThreadDpiAwarenessContext());

    /// <summary>读取指定窗口的 DPI 感知上下文名称。</summary>
    public static string DescribeWindowContext(nint window)
        => DescribeContext(NativeMethods.GetWindowDpiAwarenessContext(window));

    private static string DescribeContext(nint context)
    {
        if (context == 0)
        {
            return "Invalid";
        }

        if (NativeMethods.AreDpiAwarenessContextsEqual(context, NativeMethods.PerMonitorV2Context))
        {
            return "PerMonitorV2";
        }

        if (NativeMethods.AreDpiAwarenessContextsEqual(context, NativeMethods.PerMonitorV1Context))
        {
            return "PerMonitorV1";
        }

        if (NativeMethods.AreDpiAwarenessContextsEqual(context, NativeMethods.SystemAwareContext))
        {
            return "System";
        }

        if (NativeMethods.AreDpiAwarenessContextsEqual(context, NativeMethods.UnawareContext))
        {
            return "Unaware";
        }

        return "Unknown";
    }

    /// <summary>读取当前线程实际生效的 DPI 感知级别。</summary>
    public static DpiAwarenessLevel GetCurrent()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 14393))
        {
            return DpiAwarenessLevel.Unaware;
        }

        return (DpiAwarenessLevel)NativeMethods.GetAwarenessFromDpiAwarenessContext(
            NativeMethods.GetThreadDpiAwarenessContext());
    }
}
