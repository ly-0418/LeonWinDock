using System.Runtime.InteropServices;

namespace LeonWinDock.Platform.Windows.Interop;

/// <summary>
/// Win32 API 的最小封装入口。后续按功能拆分到独立文件，避免单文件膨胀。
/// </summary>
internal static partial class NativeMethods
{
    /// <summary>窗口是否可见。</summary>
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool IsWindowVisible(nint hWnd);

    /// <summary>系统度量查询，索引常量后续按需补充。</summary>
    [LibraryImport("user32.dll", EntryPoint = "GetSystemMetrics")]
    internal static partial int GetSystemMetrics(int nIndex);
}
