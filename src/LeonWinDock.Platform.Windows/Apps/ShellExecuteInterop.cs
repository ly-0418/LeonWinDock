using System.Runtime.InteropServices;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// ShellExecuteExW 的最小封装。调用方传入的 lpParameters/lpDirectory 始终为 null，
/// 让 Shell 处理 .lnk 自带参数和文件关联。返回的 hProcess 在 finally 中关闭。
/// </summary>
internal static class ShellExecuteInterop
{
    private const uint SeeMaskNoCloseProcess = 0x00000040;
    private const uint SeeMaskNoAsync = 0x00000100;
    private const uint SeeMaskFlagNoUi = 0x00000400;
    private const int SwShowNormal = 1;

    internal static ShellExecutionResult Execute(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        var info = new ShellExecuteInfo
        {
            Size = (uint)Marshal.SizeOf<ShellExecuteInfo>(),
            Mask = SeeMaskNoCloseProcess | SeeMaskNoAsync | SeeMaskFlagNoUi,
            Verb = null,
            File = target,
            Parameters = null,
            Directory = null,
            Show = SwShowNormal,
        };

        var success = ShellExecuteExW(ref info);
        var lastError = success ? 0 : Marshal.GetLastWin32Error();
        var instApp = unchecked((int)info.InstApp.ToInt64());
        var processHandle = info.Process;
        int? processId = null;
        var handleClosed = false;
        try
        {
            if (processHandle != IntPtr.Zero)
            {
                var nativePid = GetProcessId(processHandle);
                if (nativePid != 0 && nativePid <= int.MaxValue)
                {
                    processId = (int)nativePid;
                }
            }
        }
        finally
        {
            if (processHandle != IntPtr.Zero)
            {
                handleClosed = CloseHandle(processHandle);
            }
        }

        return new ShellExecutionResult(success, lastError, instApp, processId, handleClosed);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellExecuteExW(ref ShellExecuteInfo executeInfo);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetProcessId(IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellExecuteInfo
    {
        public uint Size;
        public uint Mask;
        public IntPtr Hwnd;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Verb;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? File;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Parameters;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? Directory;
        public int Show;
        public IntPtr InstApp;
        public IntPtr IdList;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? ClassName;
        public IntPtr ClassKey;
        public uint HotKey;
        public IntPtr IconOrMonitor;
        public IntPtr Process;
    }
}

internal sealed record ShellExecutionResult(
    bool Success,
    int LastError,
    int InstApp,
    int? ProcessId,
    bool HandleClosed);
