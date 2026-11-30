using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Apps;

public sealed class WindowIdentityResolverTests
{
    private static readonly DateTimeOffset ObservedAt = new(2026, 11, 29, 12, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void M01Win32ExactPathMatchesAndSameNameDifferentDirectoryDoesNot()
    {
        var targetPath = PathOf("Apps", "Same", "app.exe");
        var otherPath = PathOf("Apps", "Other", "app.exe");
        var state = ResolveSingle(
            Win32Target(targetPath),
            Root(1, 100, targetPath),
            Root(2, 200, otherPath));

        Assert.True(state.IsRunning);
        Assert.Equal(1, state.WindowCount);
        Assert.Equal(1L, Assert.Single(state.Windows).NativeHandle);
    }

    [Fact]
    public void M02Win32CaseAndTrailingSlashAreNormalized()
    {
        var targetPath = PathOf("Apps", "Same", "App.EXE");
        var windowPath = PathOf("Apps", "Same", "app.exe") + "\\";
        var state = ResolveSingle(
            Win32Target(targetPath),
            Root(1, 100, windowPath));

        Assert.True(state.IsRunning);
        Assert.Equal(AppRuntimeStatus.Running, state.Status);
    }

    [Fact]
    public void M03PackagedExactAumidUsesChildIdentityButCountsRootOnce()
    {
        const string aumid = "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App";
        var root = Root(10, 1000, PathOf("WindowsApps", "Notepad.exe"), aumid: null);
        var child = Child(11, root.Handle, 1000, PathOf("WindowsApps", "Notepad.exe"), aumid);
        var state = ResolveSingle(
            PackagedTarget(aumid),
            root,
            child,
            Child(12, root.Handle, 1000, PathOf("WindowsApps", "Notepad.exe"), aumid));

        Assert.True(state.IsRunning);
        Assert.Equal(1, state.WindowCount);
        Assert.Equal(10L, Assert.Single(state.Windows).NativeHandle);
    }

    [Fact]
    public void M04PackagedAumidMissingAndOnlyPfnMatchIsAmbiguous()
    {
        const string aumid = "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App";
        var root = Root(
            10,
            1000,
            PathOf("WindowsApps", "Notepad.exe"),
            aumid: null,
            pfn: "Microsoft.WindowsNotepad_8wekyb3d8bbwe");
        var state = ResolveSingle(PackagedTarget(aumid), root);

        Assert.False(state.IsRunning);
        Assert.Equal(0, state.WindowCount);
        Assert.Equal(AppRuntimeStatus.Ambiguous, state.Status);
    }

    [Fact]
    public void M05SamePfnMultipleAppsUsesExactAumidOnly()
    {
        const string aumid = "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App";
        var exact = Root(10, 1000, PathOf("WindowsApps", "Notepad.exe"), aumid);
        var samePfnOtherApp = Root(
            20,
            2000,
            PathOf("WindowsApps", "Other.exe"),
            aumid: "Microsoft.WindowsNotepad_8wekyb3d8bbwe!Other",
            pfn: "Microsoft.WindowsNotepad_8wekyb3d8bbwe");
        var state = ResolveSingle(PackagedTarget(aumid), exact, samePfnOtherApp);

        Assert.True(state.IsRunning);
        Assert.Equal(1, state.WindowCount);
        Assert.Equal(10L, Assert.Single(state.Windows).NativeHandle);
    }

    [Fact]
    public void M06SameProcessMultipleWindowsCountsEachWindow()
    {
        var targetPath = PathOf("Apps", "Same", "app.exe");
        var state = ResolveSingle(
            Win32Target(targetPath),
            Root(1, 100, targetPath),
            Root(2, 100, targetPath));

        Assert.True(state.IsRunning);
        Assert.Equal(2, state.WindowCount);
    }

    [Fact]
    public void M07MultipleProcessesAndInstancesAccumulateWindowCount()
    {
        var targetPath = PathOf("Apps", "Same", "app.exe");
        var state = ResolveSingle(
            Win32Target(targetPath),
            Root(1, 100, targetPath),
            Root(2, 200, targetPath),
            Root(3, 200, targetPath));

        Assert.True(state.IsRunning);
        Assert.Equal(3, state.WindowCount);
    }

    [Fact]
    public void M08UwpFrameAndCoreWindowCountsFrameOnce()
    {
        const string aumid = "Microsoft.Windows.ImmersiveControlPanel_cw5n1h2txyewy!App";
        var root = Root(
            10,
            1000,
            PathOf("Windows", "System32", "ApplicationFrameHost.exe"),
            aumid: null);
        var child = Child(
            11,
            root.Handle,
            2000,
            PathOf("WindowsApps", "SystemSettings.exe"),
            aumid);
        var state = ResolveSingle(PackagedTarget(aumid), root, child);

        Assert.True(state.IsRunning);
        Assert.Equal(1, state.WindowCount);
        Assert.Equal(10L, Assert.Single(state.Windows).NativeHandle);
    }

    [Fact]
    public void M09ExplorerShellWindowsDoNotLightButFileWindowDoes()
    {
        var explorerPath = PathOf("Windows", "explorer.exe");
        var taskbar = Root(1, 100, explorerPath, windowClass: "Shell_TrayWnd");
        var desktop = Root(2, 100, explorerPath, windowClass: "Progman");
        var worker = Root(3, 100, explorerPath, windowClass: "WorkerW");
        var withoutFileWindow = ResolveSingle(Win32Target(explorerPath), taskbar, desktop, worker);
        Assert.False(withoutFileWindow.IsRunning);
        Assert.Equal(AppRuntimeStatus.Stopped, withoutFileWindow.Status);

        var fileWindow = Root(4, 100, explorerPath, windowClass: "CabinetWClass");
        var withFileWindow = ResolveSingle(Win32Target(explorerPath), taskbar, desktop, worker, fileWindow);
        Assert.True(withFileWindow.IsRunning);
        Assert.Equal(1, withFileWindow.WindowCount);
        Assert.Equal(4L, Assert.Single(withFileWindow.Windows).NativeHandle);
    }

    [Fact]
    public void M10CmdConsoleProcessListAndProcessTreeFallbackCanAttribute()
    {
        var cmdPath = PathOf("Windows", "System32", "cmd.exe");
        var conhostPath = PathOf("Windows", "System32", "conhost.exe");
        var consoleWithList = Root(
            10,
            1000,
            conhostPath,
            windowClass: "ConsoleWindowClass",
            consoleProcesses: [new ConsoleProcessInfo(2000, cmdPath)]);
        var withList = ResolveSingle(Win32Target(cmdPath), consoleWithList);
        Assert.True(withList.IsRunning);
        Assert.Equal(AppRuntimeStatus.Running, withList.Status);

        var consoleWithoutList = Root(
            20,
            3000,
            conhostPath,
            windowClass: "ConsoleWindowClass");
        var processTree = new[]
        {
            new ProcessTreeEntry(2000, 0, "cmd.exe"),
            new ProcessTreeEntry(3000, 2000, "conhost.exe"),
        };
        var withTree = ResolveSingle(
            Win32Target(cmdPath),
            WindowSnapshotOf([consoleWithoutList], processTree));
        Assert.True(withTree.IsRunning);
        Assert.Equal(AppRuntimeStatus.Running, withTree.Status);
    }

    [Fact]
    public void M10ConsoleWithNoAttributableProcessIsAmbiguous()
    {
        var cmdPath = PathOf("Windows", "System32", "cmd.exe");
        var conhostPath = PathOf("Windows", "System32", "conhost.exe");
        var console = Root(10, 1000, conhostPath, windowClass: "ConsoleWindowClass");
        var processTree = new[]
        {
            new ProcessTreeEntry(1000, 0, "conhost.exe"),
        };
        var state = ResolveSingle(
            Win32Target(cmdPath),
            WindowSnapshotOf([console], processTree));

        Assert.False(state.IsRunning);
        Assert.Equal(AppRuntimeStatus.Ambiguous, state.Status);
    }

    [Fact]
    public void M11HiddenToolOwnedAndZeroSizeWindowsAreExcluded()
    {
        var targetPath = PathOf("Apps", "Same", "app.exe");
        var state = ResolveSingle(
            Win32Target(targetPath),
            Root(1, 100, targetPath, isVisible: false),
            Root(2, 100, targetPath, isToolWindow: true),
            Root(3, 100, targetPath, isOwned: true),
            Root(4, 100, targetPath, bounds: new AppWindowBounds(0, 0, 0, 0)));

        Assert.False(state.IsRunning);
        Assert.Equal(0, state.WindowCount);
        Assert.Equal(AppRuntimeStatus.Stopped, state.Status);
    }

    [Fact]
    public void M12MinimizedAndCloakedWindowsStillCount()
    {
        var targetPath = PathOf("Apps", "Same", "app.exe");
        var state = ResolveSingle(
            Win32Target(targetPath),
            Root(1, 100, targetPath, isCloaked: true, isMinimized: true));

        Assert.True(state.IsRunning);
        Assert.Equal(1, state.WindowCount);
        Assert.True(Assert.Single(state.Windows).IsCloaked);
        Assert.True(Assert.Single(state.Windows).IsMinimized);
    }

    [Fact]
    public void M13NoTargetProducesNoItemState()
    {
        var state = WindowIdentityResolver.Resolve(
            [],
            WindowSnapshotOf([Root(1, 100, PathOf("Apps", "Same", "app.exe"))]),
            revision: 1,
            ObservedAt);

        Assert.Empty(state);
    }

    [Fact]
    public void M14MatchingDoesNotUseLaunchProcessId()
    {
        var targetPath = PathOf("Apps", "Same", "app.exe");
        var state = ResolveSingle(
            Win32Target(targetPath),
            Root(1, 9001, targetPath),
            Root(2, 9002, PathOf("Apps", "Other", "app.exe")));

        Assert.True(state.IsRunning);
        Assert.Equal(1, state.WindowCount);
        Assert.Equal(9001, Assert.Single(state.Windows).ProcessId);
    }

    [Fact]
    public void M15PackageFullNameVersionIsNotUsedForMatching()
    {
        const string aumid = "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App";
        var root = Root(
            10,
            1000,
            PathOf("WindowsApps", "Notepad.exe"),
            aumid: aumid,
            packageFullName: "Microsoft.WindowsNotepad_10.0.1.0_x64__8wekyb3d8bbwe");
        var state = ResolveSingle(PackagedTarget(aumid), root);
        Assert.True(state.IsRunning);

        var rootWithNewerVersion = Root(
            10,
            1000,
            PathOf("WindowsApps", "Notepad.exe"),
            aumid: aumid,
            packageFullName: "Microsoft.WindowsNotepad_10.0.2.0_x64__8wekyb3d8bbwe");
        var stateWithNewerVersion = ResolveSingle(PackagedTarget(aumid), rootWithNewerVersion);
        Assert.True(stateWithNewerVersion.IsRunning);
    }

    private static AppRuntimeItemState ResolveSingle(
        AppRuntimeTarget target,
        params RawWindowRecord[] windows) =>
        ResolveSingle(target, WindowSnapshotOf(windows));

    private static AppRuntimeItemState ResolveSingle(
        AppRuntimeTarget target,
        WindowSnapshot snapshot) =>
        Assert.Single(WindowIdentityResolver.Resolve([target], snapshot, revision: 1, ObservedAt));

    private static WindowSnapshot WindowSnapshotOf(
        IReadOnlyList<RawWindowRecord> windows,
        IReadOnlyList<ProcessTreeEntry>? processes = null) =>
        new(windows, processes ?? Array.Empty<ProcessTreeEntry>());

    private static AppRuntimeTarget Win32Target(string path) =>
        new(0, AppItemKind.Win32Application, path, null);

    private static AppRuntimeTarget PackagedTarget(string aumid) =>
        new(0, AppItemKind.PackagedApplication, aumid, aumid);

    private static RawWindowRecord Root(
        long handle,
        int processId,
        string path,
        string? aumid = null,
        string? pfn = null,
        string? packageFullName = null,
        string windowClass = "ApplicationWindow",
        bool isVisible = true,
        bool isToolWindow = false,
        bool isOwned = false,
        bool isCloaked = false,
        bool isMinimized = false,
        AppWindowBounds? bounds = null,
        IReadOnlyList<ConsoleProcessInfo>? consoleProcesses = null) =>
        Record(
            handle,
            handle,
            processId,
            processId,
            path,
            aumid,
            pfn,
            packageFullName,
            windowClass,
            isVisible,
            isToolWindow,
            isOwned,
            isCloaked,
            isMinimized,
            bounds ?? new AppWindowBounds(10, 10, 400, 300),
            isRoot: true,
            consoleProcesses: consoleProcesses);

    private static RawWindowRecord Child(
        long handle,
        long rootHandle,
        int processId,
        string path,
        string? aumid = null,
        string? pfn = null,
        string windowClass = "Windows.UI.Core.CoreWindow") =>
        Record(
            handle,
            rootHandle,
            processId,
            processId,
            path,
            aumid,
            pfn,
            null,
            windowClass,
            isVisible: true,
            isToolWindow: false,
            isOwned: false,
            isCloaked: false,
            isMinimized: false,
            new AppWindowBounds(10, 10, 400, 300),
            isRoot: false,
            consoleProcesses: null);

    private static RawWindowRecord Record(
        long handle,
        long rootHandle,
        int processId,
        int rootProcessId,
        string path,
        string? aumid,
        string? pfn,
        string? packageFullName,
        string windowClass,
        bool isVisible,
        bool isToolWindow,
        bool isOwned,
        bool isCloaked,
        bool isMinimized,
        AppWindowBounds bounds,
        bool isRoot,
        IReadOnlyList<ConsoleProcessInfo>? consoleProcesses) =>
        new(
            Handle: handle,
            RootHandle: rootHandle,
            ProcessId: processId,
            RootProcessId: rootProcessId,
            ExecutablePath: path,
            Aumid: aumid,
            PackageFamilyName: pfn,
            PackageFullName: packageFullName,
            WindowClass: windowClass,
            Title: "Test window",
            IsVisible: isVisible,
            IsToolWindow: isToolWindow,
            IsOwned: isOwned,
            IsCloaked: isCloaked,
            IsMinimized: isMinimized,
            Bounds: bounds,
            IsRoot: isRoot,
            ProcessAccessDenied: false,
            ConsoleProcesses: consoleProcesses ?? Array.Empty<ConsoleProcessInfo>());

    private static string PathOf(params string[] parts) =>
        Path.Combine([Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", .. parts]);
}
