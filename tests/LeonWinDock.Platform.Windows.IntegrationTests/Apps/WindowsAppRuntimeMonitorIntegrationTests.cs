using System.Diagnostics;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

public sealed class WindowsAppRuntimeMonitorIntegrationTests
{
    [DesktopFact]
    public async Task NotepadStartupAndWindowCloseUpdateMonitor()
    {
        var notepadPath = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        var target = new AppRuntimeTarget(
            0,
            AppItemKind.PackagedApplication,
            notepadPath,
            "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App");
        var monitor = new WindowsAppRuntimeMonitor();
        Process? process = null;
        try
        {
            await monitor.StartAsync([target], CancellationToken.None);
            await WaitForInitialSnapshotAsync(monitor, TimeSpan.FromSeconds(5));

            process = Process.Start(new ProcessStartInfo
            {
                FileName = notepadPath,
                UseShellExecute = false,
            });
            Assert.NotNull(process);

            var running = await WaitForItemAsync(
                monitor,
                0,
                state => state.IsRunning && state.WindowCount >= 1,
                TimeSpan.FromSeconds(8));
            Assert.True(running.IsRunning, "Notepad 未在限定时间内被 monitor 识别。");
            Assert.True(running.WindowCount >= 1);

            process.CloseMainWindow();
            if (!process.WaitForExit(TimeSpan.FromSeconds(5)))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(TimeSpan.FromSeconds(2));
            }

            var stopped = await WaitForItemAsync(
                monitor,
                0,
                state => !state.IsRunning,
                TimeSpan.FromSeconds(8));
            Assert.False(stopped.IsRunning, "Notepad 窗口关闭后 monitor 仍报告运行。");
            Assert.Equal(0, stopped.WindowCount);
        }
        finally
        {
            TryKill(process);
            await monitor.StopAsync(CancellationToken.None);
        }
    }

    [DesktopFact]
    public async Task CmdConsoleAttributionIsEitherRunningOrExplicitlyAmbiguous()
    {
        var cmdPath = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var target = new AppRuntimeTarget(0, AppItemKind.Win32Application, cmdPath, null);
        var monitor = new WindowsAppRuntimeMonitor();
        Process? process = null;
        try
        {
            await monitor.StartAsync([target], CancellationToken.None);
            await WaitForInitialSnapshotAsync(monitor, TimeSpan.FromSeconds(5));

            process = Process.Start(new ProcessStartInfo
            {
                FileName = cmdPath,
                Arguments = "/k title LeonWinDock-Monitor-Cmd",
                UseShellExecute = true,
            });
            Assert.NotNull(process);

            var state = await WaitForItemStatusAsync(
                monitor,
                0,
                status => status is AppRuntimeStatus.Running or AppRuntimeStatus.Ambiguous,
                TimeSpan.FromSeconds(10));
            Assert.True(
                state.Status is AppRuntimeStatus.Running or AppRuntimeStatus.Ambiguous,
                $"cmd 状态既不是 Running 也不是 Ambiguous：{state.Status}");
        }
        finally
        {
            process?.CloseMainWindow();
            if (process is not null && !process.WaitForExit(TimeSpan.FromSeconds(3)))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(TimeSpan.FromSeconds(2));
            }

            await monitor.StopAsync(CancellationToken.None);
        }
    }

    [DesktopFact]
    public async Task SettingsUwpFrameAndChildAreRecognizedAsOneWindow()
    {
        const string aumid = "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel";
        var before = GetProcessIds("SystemSettings");
        var monitor = new WindowsAppRuntimeMonitor();
        try
        {
            await monitor.StartAsync(
                [new AppRuntimeTarget(0, AppItemKind.PackagedApplication, "ms-settings:", aumid)],
                CancellationToken.None);
            await WaitForInitialSnapshotAsync(monitor, TimeSpan.FromSeconds(5));

            Process.Start(new ProcessStartInfo
            {
                FileName = "ms-settings:",
                UseShellExecute = true,
            });

            var state = await WaitForItemAsync(
                monitor,
                0,
                item => item.IsRunning && item.WindowCount == 1,
                TimeSpan.FromSeconds(10));
            Assert.True(state.IsRunning);
            Assert.Equal(1, state.WindowCount);
        }
        finally
        {
            foreach (var processId in GetProcessIds("SystemSettings").Except(before))
            {
                TryKill(processId);
            }

            await monitor.StopAsync(CancellationToken.None);
        }
    }

    [DesktopFact]
    public async Task PaintExecutionAliasResolvesToPackagedIdentity()
    {
        const string aumid = "Microsoft.Paint_8wekyb3d8bbwe!App";
        var aliasPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "WindowsApps",
            "mspaint.exe");
        Assert.True(File.Exists(aliasPath), $"Paint 执行别名不存在：{aliasPath}");

        var before = GetProcessIds("PaintApp", "mspaint");
        var monitor = new WindowsAppRuntimeMonitor();
        try
        {
            await monitor.StartAsync(
                [
                    new AppRuntimeTarget(0, AppItemKind.PackagedApplication, aliasPath, aumid),
                    new AppRuntimeTarget(1, AppItemKind.PackagedApplication, aliasPath, null),
                ],
                CancellationToken.None);
            await WaitForInitialSnapshotAsync(monitor, TimeSpan.FromSeconds(5));

            Process.Start(new ProcessStartInfo
            {
                FileName = aliasPath,
                UseShellExecute = true,
            });

            var stateByAumid = await WaitForItemAsync(
                monitor,
                0,
                item => item.IsRunning && item.WindowCount >= 1,
                TimeSpan.FromSeconds(10));
            Assert.True(stateByAumid.IsRunning);
            Assert.True(stateByAumid.WindowCount >= 1);

            var stateByNormalizedAliasPath = await WaitForItemAsync(
                monitor,
                1,
                item => item.IsRunning && item.WindowCount >= 1,
                TimeSpan.FromSeconds(10));
            Assert.True(stateByNormalizedAliasPath.IsRunning);
            Assert.True(stateByNormalizedAliasPath.WindowCount >= 1);
        }
        finally
        {
            foreach (var processId in GetProcessIds("PaintApp", "mspaint").Except(before))
            {
                TryKill(processId);
            }

            await monitor.StopAsync(CancellationToken.None);
        }
    }

    private static async Task WaitForInitialSnapshotAsync(
        WindowsAppRuntimeMonitor monitor,
        TimeSpan timeout)
    {
        await WaitUntilAsync(
            () => monitor.Current.Health != AppRuntimeMonitorHealth.Unavailable,
            timeout,
            "monitor 首个快照超时。");
    }

    private static async Task<AppRuntimeItemState> WaitForItemAsync(
        WindowsAppRuntimeMonitor monitor,
        int itemIndex,
        Func<AppRuntimeItemState, bool> predicate,
        TimeSpan timeout)
    {
        await WaitUntilAsync(
            () =>
            {
                var item = FindItem(monitor.Current, itemIndex);
                return item is not null && predicate(item);
            },
            timeout,
            $"等待 item {itemIndex} 状态超时。当前：{Describe(monitor.Current)}");
        return FindItem(monitor.Current, itemIndex)!;
    }

    private static async Task<AppRuntimeItemState> WaitForItemStatusAsync(
        WindowsAppRuntimeMonitor monitor,
        int itemIndex,
        Func<AppRuntimeStatus, bool> predicate,
        TimeSpan timeout)
    {
        await WaitUntilAsync(
            () =>
            {
                var item = FindItem(monitor.Current, itemIndex);
                return item is not null && predicate(item.Status);
            },
            timeout,
            $"等待 item {itemIndex} 状态超时。当前：{Describe(monitor.Current)}");
        return FindItem(monitor.Current, itemIndex)!;
    }

    private static AppRuntimeItemState? FindItem(AppRuntimeSnapshot snapshot, int itemIndex) =>
        snapshot.Items.FirstOrDefault(item => item.ItemIndex == itemIndex);

    private static string Describe(AppRuntimeSnapshot snapshot)
    {
        var items = snapshot.Items
            .Select(item =>
                $"#{item.ItemIndex}:{item.Status}/run={item.IsRunning}/windows={item.WindowCount}")
            .ToArray();
        return $"health={snapshot.Health}, stale={snapshot.IsStale}, items=[{string.Join("; ", items)}]";
    }

    private static async Task WaitUntilAsync(
        Func<bool> predicate,
        TimeSpan timeout,
        string failureMessage)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            if (predicate())
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.True(predicate(), failureMessage);
    }

    private static HashSet<int> GetProcessIds(params string[] names)
    {
        var result = new HashSet<int>();
        foreach (var name in names)
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    result.Add(process.Id);
                }
            }
        }

        return result;
    }

    private static void TryKill(Process? process)
    {
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(2000);
            }
        }
        catch (InvalidOperationException)
        {
            // 已退出。
        }
    }

    private static void TryKill(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(2000);
            }
        }
        catch (ArgumentException)
        {
            // 已退出。
        }
        catch (InvalidOperationException)
        {
            // 查询与终止之间退出。
        }
    }
}
