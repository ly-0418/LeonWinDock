using System.Text;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// 纯身份解析器：把一次 <see cref="WindowSnapshot"/> 映射为 per-target 状态。
/// 不调用 Win32，不持有 HWND，不依赖启动 PID；所有歧义在状态中显式表达。
/// </summary>
internal static class WindowIdentityResolver
{
    private const string ExplorerProcessName = "explorer.exe";
    private const string ExplorerWindowClass = "CabinetWClass";
    private const string ExplorerAltWindowClass = "ExploreWClass";
    private const string ConsoleTargetName = "cmd.exe";
    private const string ConsoleWindowClass = "ConsoleWindowClass";
    private const string WindowsTerminalWindowClass = "CASCADIA_HOSTING_WINDOW_CLASS";

    private static readonly HashSet<string> ShellInfrastructureClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Progman",
        "WorkerW",
    };

    internal static IReadOnlyList<AppRuntimeItemState> Resolve(
        IReadOnlyList<AppRuntimeTarget> targets,
        WindowSnapshot snapshot,
        long revision,
        DateTimeOffset observedAt)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(snapshot);

        var roots = BuildRoots(snapshot.Windows);
        var pathCache = new PathCache();
        var result = new List<AppRuntimeItemState>(targets.Count);
        foreach (var target in targets)
        {
            result.Add(ResolveTarget(target, roots, snapshot.Processes, pathCache, revision, observedAt));
        }

        return result;
    }

    private static List<RootWindow> BuildRoots(IReadOnlyList<RawWindowRecord> windows)
    {
        var childrenByRoot = windows
            .Where(window => !window.IsRoot)
            .GroupBy(window => window.RootHandle)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<RawWindowRecord>)group.ToArray());

        var roots = new List<RootWindow>();
        var seen = new HashSet<long>();
        foreach (var window in windows)
        {
            if (!window.IsRoot || !seen.Add(window.Handle))
            {
                continue;
            }

            roots.Add(new RootWindow(
                window,
                childrenByRoot.GetValueOrDefault(window.Handle, Array.Empty<RawWindowRecord>())));
        }

        return roots;
    }

    private static AppRuntimeItemState ResolveTarget(
        AppRuntimeTarget target,
        IReadOnlyList<RootWindow> roots,
        IReadOnlyList<ProcessTreeEntry> processes,
        PathCache pathCache,
        long revision,
        DateTimeOffset observedAt)
    {
        if (target.Kind is not (AppItemKind.Win32Application or AppItemKind.PackagedApplication))
        {
            return State(target, [], AppRuntimeStatus.Unknown, revision, observedAt);
        }

        var targetPath = ResolveTargetPath(target.LaunchTarget);
        var targetIsExplorer = IsExplorerTarget(targetPath);
        var targetIsConsole = IsConsoleTarget(targetPath);
        var targetPfn = GetPackageFamilyName(target.Aumid);
        var effective = new List<AppRuntimeWindow>();
        var sawAmbiguous = false;
        var sawAccessDenied = false;
        var sawRelatedConsole = false;

        foreach (var root in roots)
        {
            if (!IsEffectiveRoot(root.Root, targetIsExplorer))
            {
                continue;
            }

            var records = new[] { root.Root }.Concat(root.Children).ToArray();
            if (target.Kind == AppItemKind.PackagedApplication)
            {
                var match = MatchPackaged(target, targetPath, records, targetPfn, pathCache, out var ambiguous, out var accessDenied);
                sawAmbiguous |= ambiguous;
                sawAccessDenied |= accessDenied;
                if (match is not null)
                {
                    effective.Add(ToRuntimeWindow(root.Root, match));
                }

                continue;
            }

            if (targetIsConsole)
            {
                var match = MatchConsole(targetPath, root, processes, pathCache, out var ambiguous, out var accessDenied, out var related);
                sawAmbiguous |= ambiguous;
                sawAccessDenied |= accessDenied;
                sawRelatedConsole |= related;
                if (match is not null)
                {
                    effective.Add(ToRuntimeWindow(root.Root, match));
                }

                continue;
            }

            var win32Match = MatchWin32(targetPath, records, pathCache);
            if (win32Match is not null)
            {
                effective.Add(ToRuntimeWindow(root.Root, win32Match));
            }
            else
            {
                sawAccessDenied |= records.Any(record => record.ProcessAccessDenied);
            }
        }

        var status = effective.Count > 0
            ? AppRuntimeStatus.Running
            : sawAmbiguous
                ? AppRuntimeStatus.Ambiguous
                : sawAccessDenied
                    ? AppRuntimeStatus.AccessDenied
                    : targetIsConsole && sawRelatedConsole
                        ? AppRuntimeStatus.Ambiguous
                        : AppRuntimeStatus.Stopped;

        return State(target, effective, status, revision, observedAt);
    }

    private static AppRuntimeItemState State(
        AppRuntimeTarget target,
        IReadOnlyList<AppRuntimeWindow> windows,
        AppRuntimeStatus status,
        long revision,
        DateTimeOffset observedAt)
    {
        var ordered = windows
            .OrderBy(window => window.NativeHandle)
            .ToArray();
        return new AppRuntimeItemState(
            target.ItemIndex,
            IsRunning: ordered.Length > 0,
            WindowCount: ordered.Length,
            Windows: ordered,
            Status: status,
            Revision: revision,
            ObservedAt: observedAt);
    }

    private static RawWindowRecord? MatchPackaged(
        AppRuntimeTarget target,
        string? targetPath,
        IReadOnlyList<RawWindowRecord> records,
        string? targetPfn,
        PathCache pathCache,
        out bool ambiguous,
        out bool accessDenied)
    {
        ambiguous = false;
        accessDenied = false;
        var targetAumid = string.IsNullOrWhiteSpace(target.Aumid) ? null : target.Aumid.Trim();

        foreach (var record in records)
        {
            if (targetAumid is not null
                && record.Aumid is not null
                && string.Equals(record.Aumid, targetAumid, StringComparison.OrdinalIgnoreCase))
            {
                return record;
            }
        }

        if (targetPath is not null)
        {
            foreach (var record in records)
            {
                var path = pathCache.Normalize(record.ExecutablePath);
                if (path is not null && string.Equals(path, targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    return record;
                }
            }
        }

        foreach (var record in records)
        {
            if (record.ProcessAccessDenied)
            {
                accessDenied = true;
            }

            if (targetPfn is not null
                && record.PackageFamilyName is not null
                && string.Equals(record.PackageFamilyName, targetPfn, StringComparison.OrdinalIgnoreCase))
            {
                ambiguous = true;
            }
        }

        return null;
    }

    private static RawWindowRecord? MatchWin32(
        string? targetPath,
        IReadOnlyList<RawWindowRecord> records,
        PathCache pathCache)
    {
        if (targetPath is null)
        {
            return null;
        }

        foreach (var record in records)
        {
            var path = pathCache.Normalize(record.ExecutablePath);
            if (path is not null && string.Equals(path, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                return record;
            }
        }

        return null;
    }

    private static RawWindowRecord? MatchConsole(
        string? targetPath,
        RootWindow root,
        IReadOnlyList<ProcessTreeEntry> processes,
        PathCache pathCache,
        out bool ambiguous,
        out bool accessDenied,
        out bool related)
    {
        ambiguous = false;
        accessDenied = false;
        related = false;
        var records = new[] { root.Root }.Concat(root.Children).ToArray();
        if (targetPath is null)
        {
            return null;
        }

        var direct = MatchWin32(targetPath, records, pathCache);
        if (direct is not null)
        {
            return direct;
        }

        var consoleRecords = records
            .Where(record => IsConsoleWindowClass(record.WindowClass) || record.ConsoleProcesses.Count > 0)
            .ToArray();
        if (consoleRecords.Length == 0)
        {
            return null;
        }

        foreach (var record in consoleRecords)
        {
            foreach (var process in record.ConsoleProcesses)
            {
                var processPath = pathCache.Normalize(process.ExecutablePath);
                if (processPath is not null
                    && string.Equals(processPath, targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    return record;
                }

                if (processPath is null
                    && IsTargetProcessName(process.ProcessId, targetPath, processes)
                    && IsProcessTreeRelated(record.ProcessId, process.ProcessId, processes))
                {
                    related = true;
                    return record;
                }
            }

            if (record.ProcessAccessDenied)
            {
                accessDenied = true;
            }

            if (record.ConsoleProcesses.Count == 0)
            {
                var treeMatch = FindConsoleProcessTreeMatch(record.ProcessId, targetPath, processes);
                if (treeMatch is not null)
                {
                    related = true;
                    return record;
                }
            }
        }

        if (consoleRecords.Any(record => record.ProcessAccessDenied))
        {
            accessDenied = true;
        }

        ambiguous = true;
        return null;
    }

    private static bool IsTargetProcessName(
        int processId,
        string targetPath,
        IReadOnlyList<ProcessTreeEntry> processes)
    {
        var targetName = Path.GetFileName(targetPath);
        return processes.Any(
            process => process.ProcessId == processId
                && process.ExecutableName is not null
                && string.Equals(process.ExecutableName, targetName, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsProcessTreeRelated(
        int hostProcessId,
        int candidateProcessId,
        IReadOnlyList<ProcessTreeEntry> processes)
    {
        if (hostProcessId == candidateProcessId)
        {
            return true;
        }

        var byId = processes.ToDictionary(process => process.ProcessId);
        return IsAncestor(hostProcessId, candidateProcessId, byId)
            || IsAncestor(candidateProcessId, hostProcessId, byId);
    }

    private static bool IsAncestor(
        int ancestorProcessId,
        int descendantProcessId,
        IReadOnlyDictionary<int, ProcessTreeEntry> processes)
    {
        var current = descendantProcessId;
        var visited = new HashSet<int>();
        for (var depth = 0; depth < 64; depth++)
        {
            if (!visited.Add(current))
            {
                return false;
            }

            var entry = processes.GetValueOrDefault(current);
            if (entry is null || entry.ParentProcessId == 0)
            {
                return false;
            }

            if (entry.ParentProcessId == ancestorProcessId)
            {
                return true;
            }

            current = entry.ParentProcessId;
        }

        return false;
    }

    private static RawWindowRecord? FindConsoleProcessTreeMatch(
        int hostProcessId,
        string targetPath,
        IReadOnlyList<ProcessTreeEntry> processes)
    {
        var targetName = Path.GetFileName(targetPath);
        var byId = processes.ToDictionary(process => process.ProcessId);
        foreach (var process in processes)
        {
            if (process.ExecutableName is null
                || !string.Equals(process.ExecutableName, targetName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (IsAncestor(process.ProcessId, hostProcessId, byId)
                || IsAncestor(hostProcessId, process.ProcessId, byId))
            {
                return new RawWindowRecord(
                    Handle: 0,
                    RootHandle: 0,
                    ProcessId: hostProcessId,
                    RootProcessId: hostProcessId,
                    ExecutablePath: targetPath,
                    Aumid: null,
                    PackageFamilyName: null,
                    PackageFullName: null,
                    WindowClass: ConsoleWindowClass,
                    Title: string.Empty,
                    IsVisible: true,
                    IsToolWindow: false,
                    IsOwned: false,
                    IsCloaked: false,
                    IsMinimized: false,
                    Bounds: new AppWindowBounds(0, 0, 0, 0),
                    IsRoot: false,
                    ProcessAccessDenied: false,
                    ConsoleProcesses: []);
            }
        }

        return null;
    }

    private static bool IsEffectiveRoot(RawWindowRecord root, bool explorerTarget)
    {
        if (!root.IsVisible || root.IsToolWindow || root.IsOwned || root.Bounds.Width <= 0 || root.Bounds.Height <= 0)
        {
            return false;
        }

        if (ShellInfrastructureClasses.Contains(root.WindowClass))
        {
            return false;
        }

        return !explorerTarget
            || string.Equals(root.WindowClass, ExplorerWindowClass, StringComparison.OrdinalIgnoreCase)
            || string.Equals(root.WindowClass, ExplorerAltWindowClass, StringComparison.OrdinalIgnoreCase);
    }

    private static AppRuntimeWindow ToRuntimeWindow(RawWindowRecord root, RawWindowRecord match) =>
        new(
            root.Handle,
            root.ProcessId,
            root.Title,
            root.Bounds,
            root.IsMinimized,
            root.IsVisible,
            root.IsCloaked,
            match.Aumid);

    private static string? ResolveTargetPath(string? target)
    {
        var normalized = NormalizePath(target);
        if (normalized is null)
        {
            return null;
        }

        if (!File.Exists(normalized))
        {
            return normalized;
        }

        try
        {
            var attributes = File.GetAttributes(normalized);
            if ((attributes & FileAttributes.ReparsePoint) == 0)
            {
                return normalized;
            }

            var info = new FileInfo(normalized);
            var linkTarget = info.ResolveLinkTarget(returnFinalTarget: true);
            if (linkTarget is not null)
            {
                return NormalizePath(linkTarget.FullName) ?? normalized;
            }

            var appExecLinkTarget = TryResolveAppExecLink(normalized);
            if (appExecLinkTarget is not null)
            {
                return NormalizePath(appExecLinkTarget) ?? normalized;
            }
        }
        catch (IOException)
        {
            // 重解析点不可解析时保留原规范化路径；无法命中则由调用方标 Ambiguous。
        }
        catch (UnauthorizedAccessException)
        {
            // 权限不足时不改变路径解释；不对 basename 做匹配。
        }

        return normalized;
    }

    private static string? TryResolveAppExecLink(string path)
    {
        var handle = NativeMethods.CreateFileForReparse(
            path,
            NativeMethods.GenericRead,
            NativeMethods.FileShareReadWriteDelete,
            0,
            NativeMethods.OpenExisting,
            NativeMethods.FileFlagBackupSemantics | NativeMethods.FileFlagOpenReparsePoint,
            0);
        if (handle == -1)
        {
            return null;
        }

        try
        {
            var buffer = new byte[16 * 1024];
            if (!NativeMethods.DeviceIoControl(
                    handle,
                    NativeMethods.FsctlGetReparsePoint,
                    0,
                    0,
                    buffer,
                    (uint)buffer.Length,
                    out var returned,
                    nint.Zero)
                || returned < 12
                || BitConverter.ToUInt32(buffer, 0) != NativeMethods.IoReparseTagAppExecLink)
            {
                return null;
            }

            var dataLength = BitConverter.ToUInt16(buffer, 4);
            var end = Math.Min(buffer.Length, 8 + dataLength);
            var position = 12; // REPARSE_DATA_BUFFER header + AppExecLink version.
            string? rootedCandidate = null;
            while (position + 1 < end)
            {
                var start = position;
                while (position + 1 < end && (buffer[position] != 0 || buffer[position + 1] != 0))
                {
                    position += 2;
                }

                if (position > start)
                {
                    var value = Encoding.Unicode.GetString(buffer, start, position - start);
                    if (Path.IsPathRooted(value))
                    {
                        rootedCandidate = value;
                    }
                }

                position += 2;
            }

            return rootedCandidate;
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    private static string? NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var expanded = Environment.ExpandEnvironmentVariables(path.Trim());
        try
        {
            expanded = Path.GetFullPath(expanded);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }

        if (expanded.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            expanded = expanded[4..];
        }

        return expanded.TrimEnd('\\', '/');
    }

    private static bool IsExplorerTarget(string? targetPath) =>
        targetPath is not null
        && string.Equals(Path.GetFileName(targetPath), ExplorerProcessName, StringComparison.OrdinalIgnoreCase);

    private static bool IsConsoleTarget(string? targetPath) =>
        targetPath is not null
        && string.Equals(Path.GetFileName(targetPath), ConsoleTargetName, StringComparison.OrdinalIgnoreCase);

    private static bool IsConsoleWindowClass(string windowClass) =>
        string.Equals(windowClass, ConsoleWindowClass, StringComparison.OrdinalIgnoreCase)
        || string.Equals(windowClass, WindowsTerminalWindowClass, StringComparison.OrdinalIgnoreCase);

    private static string? GetPackageFamilyName(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid))
        {
            return null;
        }

        var separator = aumid.IndexOf('!');
        return separator > 1 ? aumid[..separator] : null;
    }

    private sealed record RootWindow(
        RawWindowRecord Root,
        IReadOnlyList<RawWindowRecord> Children);

    /// <summary>
    /// 一次 Resolve 内复用路径规范化结果。同一可执行路径会出现在多个窗口上，
    /// 避免 200 窗口 × N target 的重复 Path.GetFullPath 开销。
    /// </summary>
    private sealed class PathCache
    {
        private readonly Dictionary<string, string?> _cache = new(StringComparer.Ordinal);

        public string? Normalize(string? path)
        {
            if (path is null)
            {
                return null;
            }

            if (_cache.TryGetValue(path, out var cached))
            {
                return cached;
            }

            var normalized = NormalizePath(path);
            _cache[path] = normalized;
            return normalized;
        }
    }
}
