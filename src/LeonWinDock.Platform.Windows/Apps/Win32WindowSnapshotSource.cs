using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// 一次窗口/进程事实采集的原始结果。身份解析器只依赖本对象，不直接调用 Win32，
/// 便于用 fake source 驱动匹配门禁。
/// </summary>
internal sealed record WindowSnapshot(
    IReadOnlyList<RawWindowRecord> Windows,
    IReadOnlyList<ProcessTreeEntry> Processes);

/// <summary>一个顶层窗口和可选 UWP 子窗口的原始记录。</summary>
internal sealed record RawWindowRecord(
    long Handle,
    long RootHandle,
    int ProcessId,
    int RootProcessId,
    string? ExecutablePath,
    string? Aumid,
    string? PackageFamilyName,
    string? PackageFullName,
    string WindowClass,
    string Title,
    bool IsVisible,
    bool IsToolWindow,
    bool IsOwned,
    bool IsCloaked,
    bool IsMinimized,
    AppWindowBounds Bounds,
    bool IsRoot,
    bool ProcessAccessDenied,
    IReadOnlyList<ConsoleProcessInfo> ConsoleProcesses);

/// <summary>Tool Help 进程快照条目；只用于控制台宿主/进程树归属。</summary>
internal sealed record ProcessTreeEntry(
    int ProcessId,
    int ParentProcessId,
    string? ExecutableName);

/// <summary>控制台关联中的进程；路径只在可读取时非空。</summary>
internal sealed record ConsoleProcessInfo(int ProcessId, string? ExecutablePath);

/// <summary>窗口事实源的测试缝；真实实现不缓存跨刷新 HWND。</summary>
internal interface IWindowSnapshotSource
{
    WindowSnapshot Capture(bool includeProcessTree);
}

/// <summary>
/// 公开 Win32 窗口事实源：EnumWindows + GetWindowThreadProcessId + 按 PID 身份解析。
/// 不注入第三方进程，不修改系统文件，不需要管理员权限。
/// </summary>
internal sealed class Win32WindowSnapshotSource : IWindowSnapshotSource
{
    private const string ApplicationFrameHostProcess = "ApplicationFrameHost.exe";
    private const string ApplicationFrameWindowClass = "ApplicationFrameWindow";
    private const string ConsoleWindowClass = "ConsoleWindowClass";
    private const string WindowsTerminalWindowClass = "CASCADIA_HOSTING_WINDOW_CLASS";

    private static readonly int ProcessEntrySize = Marshal.SizeOf<NativeMethods.ProcessEntry32>();
    private static readonly int ProcessEntryIdOffset = (int)Marshal.OffsetOf<NativeMethods.ProcessEntry32>("ProcessId");
    private static readonly int ProcessEntryParentIdOffset = (int)Marshal.OffsetOf<NativeMethods.ProcessEntry32>("ParentProcessId");
    private static readonly int ProcessEntryNameOffset = (int)Marshal.OffsetOf<NativeMethods.ProcessEntry32>("ExecutableFile");

    public WindowSnapshot Capture(bool includeProcessTree)
    {
        var identityCache = new Dictionary<int, ProcessIdentity>();
        var windows = new List<RawWindowRecord>();
        var classNameBuffer = new char[256];
        var titleBuffer = new char[512];

        NativeMethods.EnumWindows(
            (window, _) =>
            {
                CaptureTopLevelWindow(
                    window,
                    identityCache,
                    includeProcessTree,
                    classNameBuffer,
                    titleBuffer,
                    windows);
                return true;
            },
            0);

        var processes = includeProcessTree && windows.Any(window => IsConsoleWindowClass(window.WindowClass))
            ? CaptureProcessTree()
            : Array.Empty<ProcessTreeEntry>();

        return new WindowSnapshot(windows, processes);
    }

    private static readonly IReadOnlyDictionary<int, string?> EmptyProcessNames =
        new Dictionary<int, string?>();


    private static void CaptureTopLevelWindow(
        nint window,
        IDictionary<int, ProcessIdentity> identityCache,
        bool includeProcessTree,
        char[] classNameBuffer,
        char[] titleBuffer,
        List<RawWindowRecord> windows)
    {
        if (!NativeMethods.IsWindowVisible(window))
        {
            return;
        }

        var processId = GetProcessId(window);
        if (processId == 0)
        {
            return;
        }

        var identity = ResolveProcessIdentity(processId, identityCache);
        var raw = CreateRawWindow(
            window,
            rootHandle: window,
            processId,
            rootProcessId: processId,
            isRoot: true,
            identity,
            includeProcessTree,
            classNameBuffer,
            titleBuffer);
        windows.Add(raw);

        var ownerName = raw.ExecutablePath is null ? null : Path.GetFileName(raw.ExecutablePath);
        if (!ShouldCaptureChildren(raw.WindowClass, ownerName))
        {
            return;
        }

        NativeMethods.EnumChildWindows(
            window,
            (child, _) =>
            {
                var childProcessId = GetProcessId(child);
                if (childProcessId == 0)
                {
                    return true;
                }

                var childIdentity = ResolveProcessIdentity(childProcessId, identityCache);
                windows.Add(CreateRawWindow(
                    child,
                    rootHandle: window,
                    childProcessId,
                    rootProcessId: processId,
                    isRoot: false,
                    childIdentity,
                    includeProcessTree,
                    classNameBuffer,
                    titleBuffer));
                return true;
            },
            0);
    }

    private static bool ShouldCaptureChildren(string windowClass, string? ownerName) =>
        string.Equals(windowClass, ApplicationFrameWindowClass, StringComparison.OrdinalIgnoreCase)
        || string.Equals(ownerName, ApplicationFrameHostProcess, StringComparison.OrdinalIgnoreCase);

    private static RawWindowRecord CreateRawWindow(
        nint window,
        nint rootHandle,
        int processId,
        int rootProcessId,
        bool isRoot,
        ProcessIdentity identity,
        bool includeProcessTree,
        char[] classNameBuffer,
        char[] titleBuffer)
    {
        var className = GetWindowClass(window, classNameBuffer);
        var title = GetWindowTitle(window, titleBuffer);
        var style = NativeMethods.GetWindowLongPtr(window, NativeMethods.GwlExStyle);
        var isToolWindow = ((long)style & NativeMethods.WsExToolWindow) != 0;
        var isOwned = NativeMethods.GetWindow(window, NativeMethods.GwOwner) != 0;
        var isVisible = NativeMethods.IsWindowVisible(window);
        var isMinimized = NativeMethods.IsIconic(window);
        var bounds = GetWindowBounds(window);
        var isCloaked = GetIsCloaked(window);
        var consoleProcesses = includeProcessTree && IsConsoleWindowClass(className)
            ? CaptureConsoleProcesses(processId)
            : Array.Empty<ConsoleProcessInfo>();

        return new RawWindowRecord(
            Handle: (long)window,
            RootHandle: (long)rootHandle,
            ProcessId: processId,
            RootProcessId: rootProcessId,
            ExecutablePath: identity.ExecutablePath,
            Aumid: identity.Aumid,
            PackageFamilyName: identity.PackageFamilyName,
            PackageFullName: identity.PackageFullName,
            WindowClass: className,
            Title: title,
            IsVisible: isVisible,
            IsToolWindow: isToolWindow,
            IsOwned: isOwned,
            IsCloaked: isCloaked,
            IsMinimized: isMinimized,
            Bounds: bounds,
            IsRoot: isRoot,
            ProcessAccessDenied: identity.AccessDenied,
            ConsoleProcesses: consoleProcesses);
    }

    private static bool IsConsoleWindowClass(string className) =>
        string.Equals(className, ConsoleWindowClass, StringComparison.OrdinalIgnoreCase)
        || string.Equals(className, WindowsTerminalWindowClass, StringComparison.OrdinalIgnoreCase);

    private static ProcessIdentity ResolveProcessIdentity(
        int processId,
        IDictionary<int, ProcessIdentity> cache)
    {
        if (cache.TryGetValue(processId, out var cached))
        {
            return cached;
        }

        var identity = ReadProcessIdentity(processId);
        cache[processId] = identity;
        return identity;
    }

    private static ProcessIdentity ReadProcessIdentity(int processId)
    {
        var handle = NativeMethods.OpenProcess(
            NativeMethods.ProcessQueryLimitedInformation,
            inheritHandle: false,
            (uint)processId);
        if (handle == 0)
        {
            var error = Marshal.GetLastWin32Error();
            return new ProcessIdentity(
                ExecutablePath: null,
                Aumid: null,
                PackageFamilyName: null,
                PackageFullName: null,
                AccessDenied: error == NativeMethods.ErrorAccessDenied);
        }

        try
        {
            return new ProcessIdentity(
                ExecutablePath: ReadExecutablePath(handle),
                Aumid: ReadAppModelString(handle, NativeMethods.GetApplicationUserModelId),
                PackageFamilyName: ReadAppModelString(handle, NativeMethods.GetPackageFamilyName),
                PackageFullName: ReadAppModelString(handle, NativeMethods.GetPackageFullName),
                AccessDenied: false);
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    private static string? ReadExecutablePath(nint process)
    {
        var buffer = new char[1024];
        var size = (uint)buffer.Length;
        if (NativeMethods.QueryFullProcessImageName(process, 0, buffer, ref size))
        {
            return new string(buffer, 0, (int)size).TrimEnd('\0');
        }

        if (Marshal.GetLastWin32Error() != NativeMethods.ErrorInsufficientBuffer || size <= buffer.Length)
        {
            return null;
        }

        buffer = new char[(int)size];
        size = (uint)buffer.Length;
        return NativeMethods.QueryFullProcessImageName(process, 0, buffer, ref size)
            ? new string(buffer, 0, (int)size).TrimEnd('\0')
            : null;
    }

    private delegate int AppModelStringReader(nint process, ref uint length, char[]? buffer);

    private static string? ReadAppModelString(
        nint process,
        AppModelStringReader reader)
    {
        var length = 0u;
        var result = reader(process, ref length, null);
        if (result != NativeMethods.ErrorInsufficientBuffer || length == 0)
        {
            return null;
        }

        var buffer = new char[(int)length];
        result = reader(process, ref length, buffer);
        return result == 0
            ? new string(buffer).TrimEnd('\0')
            : null;
    }

    private static IReadOnlyList<ConsoleProcessInfo> CaptureConsoleProcesses(int ownerProcessId)
    {
        if (!NativeMethods.AttachConsole((uint)ownerProcessId))
        {
            return Array.Empty<ConsoleProcessInfo>();
        }

        try
        {
            var ids = new uint[256];
            var count = NativeMethods.GetConsoleProcessList(ids, (uint)ids.Length);
            if (count == 0 || count > ids.Length)
            {
                return Array.Empty<ConsoleProcessInfo>();
            }

            var result = new List<ConsoleProcessInfo>((int)count);
            for (var index = 0; index < (int)count; index++)
            {
                var processId = (int)ids[index];
                result.Add(new ConsoleProcessInfo(processId, ReadProcessPath(processId)));
            }

            return result;
        }
        finally
        {
            NativeMethods.FreeConsole();
        }
    }

    private static string? ReadProcessPath(int processId)
    {
        var handle = NativeMethods.OpenProcess(
            NativeMethods.ProcessQueryLimitedInformation,
            inheritHandle: false,
            (uint)processId);
        if (handle == 0)
        {
            return null;
        }

        try
        {
            return ReadExecutablePath(handle);
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    private static IReadOnlyList<ProcessTreeEntry> CaptureProcessTree()
    {
        var snapshot = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.Th32csSnapProcess, 0);
        if (snapshot == 0 || snapshot == -1)
        {
            return Array.Empty<ProcessTreeEntry>();
        }

        try
        {
            var buffer = Marshal.AllocHGlobal(ProcessEntrySize);
            try
            {
                Marshal.WriteInt32(buffer, 0, ProcessEntrySize);
                var result = new List<ProcessTreeEntry>();
                var hasEntry = NativeMethods.Process32FirstRaw(snapshot, buffer);
                while (hasEntry)
                {
                    var processId = Marshal.ReadInt32(buffer, ProcessEntryIdOffset);
                    var parentProcessId = Marshal.ReadInt32(buffer, ProcessEntryParentIdOffset);
                    var name = Marshal.PtrToStringUni(buffer + ProcessEntryNameOffset);
                    result.Add(new ProcessTreeEntry(
                        processId,
                        parentProcessId,
                        string.IsNullOrWhiteSpace(name) ? null : name));
                    hasEntry = NativeMethods.Process32NextRaw(snapshot, buffer);
                }

                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            NativeMethods.CloseHandle(snapshot);
        }
    }

    private static int GetProcessId(nint window)
    {
        var threadId = NativeMethods.GetWindowThreadProcessId(window, out var processId);
        return threadId == 0 || processId > int.MaxValue ? 0 : (int)processId;
    }

    private static string GetWindowClass(nint window, char[] buffer)
    {
        var length = NativeMethods.GetClassName(window, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    private static string GetWindowTitle(nint window, char[] buffer)
    {
        var length = NativeMethods.GetWindowText(window, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    private static AppWindowBounds GetWindowBounds(nint window)
    {
        if (!NativeMethods.GetWindowRect(window, out var rect))
        {
            return new AppWindowBounds(0, 0, 0, 0);
        }

        return new AppWindowBounds(
            rect.Left,
            rect.Top,
            Math.Max(0, rect.Right - rect.Left),
            Math.Max(0, rect.Bottom - rect.Top));
    }

    private static bool GetIsCloaked(nint window)
    {
        var result = NativeMethods.DwmGetWindowAttribute(
            window,
            NativeMethods.DwmwaCloaked,
            out var cloaked,
            sizeof(int));
        return result == 0 && cloaked != 0;
    }

    private sealed record ProcessIdentity(
        string? ExecutablePath,
        string? Aumid,
        string? PackageFamilyName,
        string? PackageFullName,
        bool AccessDenied);
}
