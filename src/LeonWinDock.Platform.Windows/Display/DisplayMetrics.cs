using System.ComponentModel;
using System.Runtime.InteropServices;
using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Display;

/// <summary>物理像素矩形。</summary>
public readonly struct PixelRect(int left, int top, int right, int bottom)
{
    public int Left { get; } = left;

    public int Top { get; } = top;

    public int Right { get; } = right;

    public int Bottom { get; } = bottom;

    public int Width => Right - Left;

    public int Height => Bottom - Top;
}

/// <summary>主显示器的范围、工作区与 DPI。</summary>
/// <param name="Bounds">整块屏幕的范围。</param>
/// <param name="WorkArea">工作区：扣除任务栏等应用桌面工具栏之后的区域。</param>
/// <param name="Dpi">显示器 DPI，96 表示 100% 缩放。</param>
public sealed record PrimaryDisplayInfo(PixelRect Bounds, PixelRect WorkArea, uint Dpi)
{
    /// <summary>DIP 到物理像素的缩放系数，96 DPI 时为 1。</summary>
    public float Scale => Dpi / 96f;
}

/// <summary>显示器信息查询。坐标为当前进程 DPI 感知级别下的物理像素。</summary>
public static class DisplayMetrics
{
    private const uint MonitorDefaultToPrimary = 1;
    private const uint MonitorDefaultToNearest = 2;
    private const int MdtEffectiveDpi = 0;
    private const uint DefaultDpi = 96;

    /// <summary>
    /// 读取主显示器的范围、工作区与 DPI。
    /// 坐标取决于进程的 DPI 感知级别：不感知的进程读到的是系统虚拟化后的数值，与其窗口坐标一致。
    /// </summary>
    public static PrimaryDisplayInfo GetPrimary()
    {
        var monitor = NativeMethods.MonitorFromPoint(default, MonitorDefaultToPrimary);
        if (monitor == 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "获取主显示器句柄失败。");
        }

        return ReadMonitor(monitor);
    }

    /// <summary>读取窗口所在显示器的范围、工作区与 DPI；窗口无效时回退到主显示器。</summary>
    public static PrimaryDisplayInfo GetForWindow(nint hwnd)
    {
        var monitor = hwnd == 0
            ? 0
            : NativeMethods.MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor == 0)
        {
            return GetPrimary();
        }

        return ReadMonitor(monitor);
    }

    /// <summary>读取窗口当前 DPI；窗口句柄无效时返回 0。</summary>
    public static uint GetWindowDpi(nint hwnd) => NativeMethods.GetDpiForWindow(hwnd);

    /// <summary>读取系统 DPI；用于诊断进程启动时的系统级视图。</summary>
    public static uint GetSystemDpi() => NativeMethods.GetDpiForSystem();

    private static PrimaryDisplayInfo ReadMonitor(nint monitor)
    {
        var info = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "读取显示器信息失败。");
        }

        var dpi = DefaultDpi;
        var result = NativeMethods.GetDpiForMonitor(monitor, MdtEffectiveDpi, out var dpiX, out _);
        if (result == 0 && dpiX > 0)
        {
            dpi = dpiX;
        }

        return new PrimaryDisplayInfo(
            new PixelRect(info.RcMonitor.Left, info.RcMonitor.Top, info.RcMonitor.Right, info.RcMonitor.Bottom),
            new PixelRect(info.RcWork.Left, info.RcWork.Top, info.RcWork.Right, info.RcWork.Bottom),
            dpi);
    }
}
