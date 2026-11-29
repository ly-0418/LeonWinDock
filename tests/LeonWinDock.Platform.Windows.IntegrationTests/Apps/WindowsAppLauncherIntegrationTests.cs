using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

public sealed class WindowsAppLauncherIntegrationTests
{
    [DesktopFact]
    public async Task ExecutableSelfExitReturnsPidAndLeavesNoOrphan()
    {
        var launcher = new WindowsAppLauncher();
        try
        {
            var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.Executable,
                Target = cmd,
                Arguments = ["/c", "exit", "0"],
            });

            Assert.True(result.IsSuccess, Describe(result));
            Assert.NotNull(result.ProcessId);
            await WaitForExitAsync(result.ProcessId!.Value, TimeSpan.FromSeconds(3));
            AssertProcessGone(result.ProcessId.Value);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [DesktopFact]
    public async Task ShortcutUsesShellArgumentsAndWorkingDirectory()
    {
        var workDirectory = CreateTempDirectory("shortcut");
        var marker = Path.Combine(workDirectory, "cwd.txt");
        string? shortcut = null;
        var launcher = new WindowsAppLauncher();
        try
        {
            var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var command = $"/c echo %CD%>\"{marker}\"";
            shortcut = CreateShortcut(cmd, command, workDirectory);

            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.ShortcutFile,
                Target = shortcut,
            });

            Assert.True(result.IsSuccess, Describe(result));
            await WaitForFileAsync(marker, TimeSpan.FromSeconds(3));
            var actual = File.ReadAllText(marker).Trim().TrimEnd('\\');
            Assert.Equal(
                Path.GetFullPath(workDirectory).TrimEnd('\\'),
                actual,
                ignoreCase: true);
        }
        finally
        {
            if (shortcut is not null)
            {
                File.Delete(shortcut);
            }

            Directory.Delete(workDirectory, recursive: true);
            await launcher.DisposeAsync();
        }
    }

    [DesktopFact]
    public async Task FileSystemItemDirectoryUsesDefaultVerb()
    {
        var directory = CreateTempDirectory("file-system");
        var launcher = new WindowsAppLauncher();
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.FileSystemItem,
                Target = directory,
            });

            Assert.True(
                result.IsSuccess || result.Failure?.Kind == AppLaunchFailureKind.ShellFailure,
                Describe(result));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
            await launcher.DisposeAsync();
        }
    }

    [DesktopFact]
    public async Task StickyNotesActivationStartsAndCleanupRemovesNewProcess()
    {
        const string aumid = "Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe!App";
        var before = GetStickyNotesProcessIds();
        var launcher = new WindowsAppLauncher();
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.PackagedApplication,
                Target = aumid,
            });

            Assert.True(result.IsSuccess, Describe(result));
            await Task.Delay(300);
            var after = GetStickyNotesProcessIds();
            var newProcessIds = after.Except(before).ToArray();

            CleanupProcesses(newProcessIds);
            Assert.Empty(GetStickyNotesProcessIds().Except(before));
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [DesktopFact]
    public async Task MissingExecutableMapsToSourceNotFound()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"LeonWinDock-missing-{Guid.NewGuid():N}.exe");
        var launcher = new WindowsAppLauncher();
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.Executable,
                Target = missing,
            });

            Assert.False(result.IsSuccess);
            Assert.Equal(AppLaunchFailureKind.SourceNotFound, result.Failure!.Kind);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [DesktopFact]
    public async Task InvalidAumidMapsToPackageNotFound()
    {
        var launcher = new WindowsAppLauncher();
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.PackagedApplication,
                Target = "LeonWinDock.Definitely.Missing_8wekyb3d8bbwe!App",
            });

            Assert.False(result.IsSuccess);
            Assert.Equal(AppLaunchFailureKind.PackageNotFound, result.Failure!.Kind);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [DesktopFact]
    public async Task CorruptShortcutMapsToShellFailure()
    {
        var shortcut = Path.Combine(Path.GetTempPath(), $"LeonWinDock-corrupt-{Guid.NewGuid():N}.lnk");
        File.WriteAllBytes(shortcut, new byte[18]);
        var launcher = new WindowsAppLauncher();
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.ShortcutFile,
                Target = shortcut,
            });

            Assert.False(result.IsSuccess);
            Assert.Equal(AppLaunchFailureKind.ShellFailure, result.Failure!.Kind);
        }
        finally
        {
            File.Delete(shortcut);
            await launcher.DisposeAsync();
        }
    }

    [DesktopFact]
    public async Task LaunchCallDoesNotBlockTestThread()
    {
        var launcher = new WindowsAppLauncher();
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var task = launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.Executable,
                Target = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                Arguments = ["/c", "exit", "0"],
            });
            stopwatch.Stop();

            Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(100));
            var result = await task;
            Assert.True(result.IsSuccess, Describe(result));
            if (result.ProcessId is not null)
            {
                await WaitForExitAsync(result.ProcessId.Value, TimeSpan.FromSeconds(3));
            }
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [DesktopFact]
    public async Task LaunchAsyncReturnsPromptlyOnStaMessagePumpThread()
    {
        var launcher = new WindowsAppLauncher();
        using var ready = new ManualResetEventSlim(false);
        using var called = new ManualResetEventSlim(false);
        var uiThreadId = 0u;
        var timerTicks = 0;
        var callDuration = TimeSpan.Zero;
        Task<AppLaunchResult>? launchTask = null;
        Exception? threadFailure = null;
        int? startedPid = null;

        var uiThread = new Thread(() =>
        {
            UIntPtr timerId = UIntPtr.Zero;
            try
            {
                timerId = Native.SetTimer(IntPtr.Zero, new UIntPtr(1), 25, IntPtr.Zero);
                Native.PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
                uiThreadId = Native.GetCurrentThreadId();
                ready.Set();

                while (true)
                {
                    var getMessageResult = Native.GetMessage(out var message, IntPtr.Zero, 0, 0);
                    if (getMessageResult <= 0)
                    {
                        break;
                    }

                    if (message.MessageId == Native.WmTimer)
                    {
                        Interlocked.Increment(ref timerTicks);
                    }
                    else if (message.MessageId == Native.WmApp)
                    {
                        var stopwatch = Stopwatch.StartNew();
                        launchTask = launcher.LaunchAsync(new AppLaunchDescriptor
                        {
                            Kind = AppLaunchKind.Executable,
                            Target = Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                            Arguments = ["/c", "exit", "0"],
                        });
                        stopwatch.Stop();
                        callDuration = stopwatch.Elapsed;
                        called.Set();
                    }

                    Native.TranslateMessage(ref message);
                    Native.DispatchMessage(ref message);
                }
            }
            catch (Exception exception)
            {
                threadFailure = exception;
                ready.Set();
                called.Set();
            }
            finally
            {
                if (timerId != UIntPtr.Zero)
                {
                    Native.KillTimer(IntPtr.Zero, timerId);
                }
            }
        });
        uiThread.SetApartmentState(ApartmentState.STA);
        uiThread.IsBackground = true;

        try
        {
            uiThread.Start();
            Assert.True(ready.Wait(TimeSpan.FromSeconds(3)), "STA UI 线程消息泵未就绪。");
            Assert.True(
                Native.PostThreadMessage(uiThreadId, Native.WmApp, IntPtr.Zero, IntPtr.Zero),
                "无法向 STA UI 线程投递启动消息。");
            Assert.True(called.Wait(TimeSpan.FromSeconds(3)), "STA UI 线程未执行启动调用。");
            if (threadFailure is not null)
            {
                throw new InvalidOperationException("STA UI 线程异常。", threadFailure);
            }

            Assert.True(
                callDuration < TimeSpan.FromMilliseconds(50),
                $"LaunchAsync 在 UI 线程阻塞了 {callDuration.TotalMilliseconds:0.000} ms。");
            await Task.Delay(150);
            Assert.True(Volatile.Read(ref timerTicks) > 0, "STA UI 线程消息泵未收到 WM_TIMER。");

            var result = await launchTask!;
            Assert.True(result.IsSuccess, Describe(result));
            startedPid = result.ProcessId;
            if (startedPid is not null)
            {
                await WaitForExitAsync(startedPid.Value, TimeSpan.FromSeconds(3));
                AssertProcessGone(startedPid.Value);
            }
        }
        finally
        {
            if (uiThreadId != 0)
            {
                Native.PostThreadMessage(uiThreadId, Native.WmQuit, IntPtr.Zero, IntPtr.Zero);
            }

            uiThread.Join(TimeSpan.FromSeconds(2));
            if (startedPid is not null)
            {
                TryKill(startedPid.Value);
            }

            await launcher.DisposeAsync();
        }
    }

    private static string CreateTempDirectory(string prefix)
    {
        var path = Path.Combine(Path.GetTempPath(), $"LeonWinDock-{prefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static string CreateShortcut(string target, string arguments, string workingDirectory)
    {
        string? shortcutPath = null;
        Exception? failure = null;
        DesktopTestRunner.Run(() =>
        {
            try
            {
                shortcutPath = CreateShortcutCore(target, arguments, workingDirectory);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });

        if (failure is not null)
        {
            throw new InvalidOperationException("创建测试快捷方式失败。", failure);
        }

        return shortcutPath!;
    }

    private static string CreateShortcutCore(string target, string arguments, string workingDirectory)
    {
        var shortcutPath = Path.Combine(
            Path.GetTempPath(),
            $"LeonWinDock-lnk-{Guid.NewGuid():N}.lnk");
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell 不可用。");
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                [shortcutPath],
                CultureInfo.InvariantCulture);
            var shortcutType = shortcut!.GetType();
            SetProperty(shortcutType, shortcut, "TargetPath", target);
            SetProperty(shortcutType, shortcut, "Arguments", arguments);
            SetProperty(shortcutType, shortcut, "WorkingDirectory", workingDirectory);
            shortcutType.InvokeMember(
                "Save",
                BindingFlags.InvokeMethod,
                null,
                shortcut,
                null,
                CultureInfo.InvariantCulture);
            return shortcutPath;
        }
        finally
        {
            if (shortcut is not null)
            {
                Marshal.FinalReleaseComObject(shortcut);
            }

            if (shell is not null)
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }

    private static void SetProperty(Type type, object instance, string name, object value)
    {
        type.InvokeMember(
            name,
            BindingFlags.SetProperty,
            null,
            instance,
            [value],
            CultureInfo.InvariantCulture);
    }

    private static async Task WaitForFileAsync(string path, TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            if (File.Exists(path))
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.True(File.Exists(path), $"等待文件超时：{path}");
    }

    private static async Task WaitForExitAsync(int processId, TimeSpan timeout)
    {
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            if (IsProcessGone(processId))
            {
                return;
            }

            await Task.Delay(50);
        }

        TryKill(processId);
    }

    private static void AssertProcessGone(int processId)
    {
        Assert.True(IsProcessGone(processId), $"进程 {processId} 未按预期退出，测试清理失败。");
    }

    private static bool IsProcessGone(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.HasExited;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    private static HashSet<int> GetStickyNotesProcessIds()
    {
        var ids = new HashSet<int>();
        foreach (var name in new[] { "StickyNotes", "MicrosoftStickyNotes" })
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                using (process)
                {
                    ids.Add(process.Id);
                }
            }
        }

        return ids;
    }

    private static void CleanupProcesses(IEnumerable<int> processIds)
    {
        foreach (var processId in processIds)
        {
            TryKill(processId);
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
            // 已经退出。
        }
        catch (InvalidOperationException)
        {
            // 进程在查询与终止之间退出。
        }
    }

    private static string Describe(AppLaunchResult result) =>
        result.Failure is null
            ? $"Started，PID={result.ProcessId?.ToString(CultureInfo.InvariantCulture) ?? "null"}"
            : $"{result.Status}/{result.Failure.Kind}: {result.Failure.Message}";

    private static class Native
    {
        internal const uint WmApp = 0x8000;
        internal const uint WmTimer = 0x0113;
        internal const uint WmQuit = 0x0012;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Message
        {
            public IntPtr Window;
            public uint MessageId;
            public IntPtr WParam;
            public IntPtr LParam;
            public uint Time;
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern UIntPtr SetTimer(IntPtr window, UIntPtr timerId, uint interval, IntPtr callback);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool KillTimer(IntPtr window, UIntPtr timerId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetMessage(out Message message, IntPtr window, uint min, uint max);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern bool PeekMessage(
            out Message message,
            IntPtr window,
            uint min,
            uint max,
            uint remove);

        [DllImport("user32.dll")]
        internal static extern bool TranslateMessage(ref Message message);

        [DllImport("user32.dll")]
        internal static extern IntPtr DispatchMessage(ref Message message);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool PostThreadMessage(
            uint threadId,
            uint message,
            IntPtr wParam,
            IntPtr lParam);

        [DllImport("kernel32.dll")]
        internal static extern uint GetCurrentThreadId();
    }
}
