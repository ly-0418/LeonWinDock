using System.ComponentModel;
using System.Diagnostics;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Apps;

public sealed class WindowsAppLauncherUnitTests
{
    [Fact]
    public async Task ExecutableUsesExpandedTargetArgumentsAndWorkingDirectory()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var descriptor = ExecutableDescriptor(
                @"%SystemRoot%\notepad.exe",
                ["--flag", "value with spaces", ""],
                "%SystemRoot%");

            var result = await launcher.LaunchAsync(descriptor);

            Assert.True(result.IsSuccess);
            var call = Assert.Single(channel.Calls);
            Assert.Equal(FakeChannelKind.Executable, call.Kind);
            Assert.Equal(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\notepad.exe"), call.Target);
            Assert.Equal(["--flag", "value with spaces", ""], call.Arguments!.ToArray());
            Assert.Equal(Environment.ExpandEnvironmentVariables("%SystemRoot%"), call.WorkingDirectory);
            Assert.NotEqual(Environment.CurrentManagedThreadId, call.ThreadId);
            Assert.Equal(launcher.WorkerThreadId, call.ThreadId);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task ShortcutFileUsesShellChannelAndNoCallerParameters()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        var shortcut = Path.GetTempFileName();
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.ShortcutFile,
                Target = shortcut,
            });

            Assert.True(result.IsSuccess);
            var call = Assert.Single(channel.Calls);
            Assert.Equal(FakeChannelKind.Shell, call.Kind);
            Assert.Equal(AppLaunchKind.ShortcutFile, call.ShellKind);
            Assert.Equal(shortcut, call.Target);
            Assert.Null(call.Arguments);
            Assert.Null(call.WorkingDirectory);
        }
        finally
        {
            File.Delete(shortcut);
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task FileSystemItemUsesShellChannelForDirectory()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        var directory = Directory.CreateTempSubdirectory("LeonWinDockLaunchTest-");
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.FileSystemItem,
                Target = directory.FullName,
            });

            Assert.True(result.IsSuccess);
            Assert.Null(result.ProcessId);
            var call = Assert.Single(channel.Calls);
            Assert.Equal(FakeChannelKind.Shell, call.Kind);
            Assert.Equal(AppLaunchKind.FileSystemItem, call.ShellKind);
        }
        finally
        {
            directory.Delete(recursive: true);
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task PackagedApplicationPassesSingleOpaqueArgument()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.PackagedApplication,
                Target = "Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe!App",
                Arguments = ["activation token with spaces"],
            });

            Assert.True(result.IsSuccess);
            Assert.Null(result.ProcessId);
            var call = Assert.Single(channel.Calls);
            Assert.Equal(FakeChannelKind.Packaged, call.Kind);
            Assert.Equal("Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe!App", call.Target);
            Assert.Equal("activation token with spaces", call.ActivationArgument);
            Assert.Null(call.Arguments);
            Assert.Null(call.WorkingDirectory);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task BuiltInCommandIsUnsupportedWithoutChannelCall()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.BuiltInCommand,
                Target = "builtin:noop",
            });

            Assert.Equal(AppLaunchStatus.Unsupported, result.Status);
            Assert.Equal(AppLaunchFailureKind.Unsupported, result.Failure!.Kind);
            Assert.Empty(channel.Calls);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task MissingExecutableFailsBeforeChannel()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var missing = Path.Combine(Path.GetTempPath(), $"LeonWinDock-missing-{Guid.NewGuid():N}.exe");

            var result = await launcher.LaunchAsync(ExecutableDescriptor(missing));

            Assert.False(result.IsSuccess);
            Assert.Equal(AppLaunchFailureKind.SourceNotFound, result.Failure!.Kind);
            Assert.Empty(channel.Calls);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task MissingShortcutFailsBeforeChannel()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var missing = Path.Combine(Path.GetTempPath(), $"LeonWinDock-missing-{Guid.NewGuid():N}.lnk");

            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.ShortcutFile,
                Target = missing,
            });

            Assert.Equal(AppLaunchFailureKind.SourceNotFound, result.Failure!.Kind);
            Assert.Empty(channel.Calls);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task MissingFileSystemItemFailsBeforeChannel()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var missing = Path.Combine(Path.GetTempPath(), $"LeonWinDock-missing-{Guid.NewGuid():N}");

            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.FileSystemItem,
                Target = missing,
            });

            Assert.Equal(AppLaunchFailureKind.SourceNotFound, result.Failure!.Kind);
            Assert.Empty(channel.Calls);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task InvalidTargetReturnsInvalidRequest(string? target)
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var result = await launcher.LaunchAsync(new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.Executable,
                Target = target!,
            });

            Assert.Equal(AppLaunchFailureKind.InvalidRequest, result.Failure!.Kind);
            Assert.Empty(channel.Calls);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task StructuralRulesAreEnforcedBeforeWorker()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var descriptors = new[]
            {
                new AppLaunchDescriptor
                {
                    Kind = AppLaunchKind.ShortcutFile,
                    Target = "x",
                    Arguments = ["not allowed"],
                },
                new AppLaunchDescriptor
                {
                    Kind = AppLaunchKind.FileSystemItem,
                    Target = "x",
                    WorkingDirectory = @"C:\tmp",
                },
                new AppLaunchDescriptor
                {
                    Kind = AppLaunchKind.PackagedApplication,
                    Target = "aumid",
                    Arguments = ["one", "two"],
                },
                new AppLaunchDescriptor
                {
                    Kind = AppLaunchKind.PackagedApplication,
                    Target = "aumid",
                    WorkingDirectory = @"C:\tmp",
                },
                new AppLaunchDescriptor
                {
                    Kind = AppLaunchKind.Executable,
                    Target = "x",
                    WorkingDirectory = " ",
                },
                new AppLaunchDescriptor
                {
                    Kind = (AppLaunchKind)99,
                    Target = "x",
                },
            };

            foreach (var descriptor in descriptors)
            {
                var result = await launcher.LaunchAsync(descriptor);
                Assert.Equal(AppLaunchFailureKind.InvalidRequest, result.Failure!.Kind);
            }

            Assert.Empty(channel.Calls);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task NullArgumentListIsInvalidRequest()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var descriptor = new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.Executable,
                Target = @"%SystemRoot%\notepad.exe",
                Arguments = null!,
            };

            var result = await launcher.LaunchAsync(descriptor);

            Assert.Equal(AppLaunchFailureKind.InvalidRequest, result.Failure!.Kind);
            Assert.Empty(channel.Calls);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task PreCanceledTokenReturnsCanceledTaskWithoutChannelCall()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => launcher.LaunchAsync(
                    ExecutableDescriptor(@"%SystemRoot%\notepad.exe"),
                    cts.Token));

            Assert.Empty(channel.Calls);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task CancelBeforeWorkerStartsPreventsChannelCall()
    {
        var channel = new FakeLaunchChannel();
        using var firstGate = new ManualResetEventSlim(false);
        channel.ExecutableGate = firstGate;
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var first = launcher.LaunchAsync(ExecutableDescriptor(@"%SystemRoot%\notepad.exe"));
            await channel.WaitForCallsAsync(1);

            using var cts = new CancellationTokenSource();
            var second = launcher.LaunchAsync(
                ExecutableDescriptor(@"%SystemRoot%\notepad.exe"),
                cts.Token);
            cts.Cancel();
            firstGate.Set();

            Assert.True((await first).IsSuccess);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
            Assert.Single(channel.Calls);
        }
        finally
        {
            firstGate.Set();
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task CancelAfterChannelStartsDoesNotChangeStartedResult()
    {
        var channel = new FakeLaunchChannel();
        using var gate = new ManualResetEventSlim(false);
        channel.ExecutableGate = gate;
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            using var cts = new CancellationTokenSource();
            var task = launcher.LaunchAsync(
                ExecutableDescriptor(@"%SystemRoot%\notepad.exe"),
                cts.Token);
            await channel.WaitForCallsAsync(1);

            cts.Cancel();
            gate.Set();

            var result = await task;
            Assert.True(result.IsSuccess);
            Assert.Equal(42, result.ProcessId);
        }
        finally
        {
            gate.Set();
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task DisposeCancelsQueuedJobAndWaitsForRunningJob()
    {
        var channel = new FakeLaunchChannel();
        using var gate = new ManualResetEventSlim(false);
        channel.ExecutableGate = gate;
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var first = launcher.LaunchAsync(ExecutableDescriptor(@"%SystemRoot%\notepad.exe"));
            await channel.WaitForCallsAsync(1);
            var second = launcher.LaunchAsync(ExecutableDescriptor(@"%SystemRoot%\notepad.exe"));

            var disposing = launcher.DisposeAsync().AsTask();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
            gate.Set();

            var firstResult = await first;
            Assert.True(firstResult.IsSuccess);
            await disposing;
            Assert.Single(channel.Calls);
        }
        finally
        {
            gate.Set();
        }
    }

    [Fact]
    public async Task LaunchAfterDisposeThrowsObjectDisposed()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        await launcher.DisposeAsync();

        Assert.Throws<ObjectDisposedException>(
            () => { _ = launcher.LaunchAsync(ExecutableDescriptor(@"%SystemRoot%\notepad.exe")); });
    }

    [Fact]
    public async Task LaunchCallReturnsBeforeBlockedChannelCompletes()
    {
        var channel = new FakeLaunchChannel();
        using var gate = new ManualResetEventSlim(false);
        channel.ExecutableGate = gate;
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var task = launcher.LaunchAsync(ExecutableDescriptor(@"%SystemRoot%\notepad.exe"));
            stopwatch.Stop();

            Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(50));
            Assert.False(task.IsCompleted);
            await channel.WaitForCallsAsync(1);
            Assert.False(task.IsCompleted);

            gate.Set();
            Assert.True((await task).IsSuccess);
        }
        finally
        {
            gate.Set();
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public async Task WorkerThreadIsReusedAndIsNotCallerThread()
    {
        var channel = new FakeLaunchChannel();
        var launcher = new WindowsAppLauncher(channel);
        try
        {
            await launcher.WorkerReady;
            var first = await launcher.LaunchAsync(ExecutableDescriptor(@"%SystemRoot%\notepad.exe"));
            var second = await launcher.LaunchAsync(ExecutableDescriptor(@"%SystemRoot%\notepad.exe"));

            Assert.True(first.IsSuccess);
            Assert.True(second.IsSuccess);
            Assert.Equal(2, channel.Calls.Count);
            Assert.Equal(channel.Calls[0].ThreadId, channel.Calls[1].ThreadId);
            Assert.NotEqual(Environment.CurrentManagedThreadId, channel.Calls[0].ThreadId);
        }
        finally
        {
            await launcher.DisposeAsync();
        }
    }

    [Fact]
    public void ExecutableStartInfoUsesArgumentListAndNoLegacyArguments()
    {
        var request = new ExecutableLaunchRequest(
            @"C:\Program Files\Demo\demo.exe",
            ["--flag", "value with spaces", "", "quote\"inside", "中文🙂"],
            @"C:\Program Files\Demo");

        var startInfo = WindowsLaunchChannel.CreateExecutableStartInfo(request);

        Assert.Equal(request.Target, startInfo.FileName);
        Assert.False(startInfo.UseShellExecute);
        Assert.False(startInfo.CreateNoWindow);
        Assert.Equal(string.Empty, startInfo.Arguments);
        Assert.Equal(request.Arguments, startInfo.ArgumentList.ToArray());
        Assert.Equal(request.WorkingDirectory, startInfo.WorkingDirectory);
    }

    private static AppLaunchDescriptor ExecutableDescriptor(
        string target,
        IReadOnlyList<string> arguments = null!,
        string? workingDirectory = null) =>
        new()
        {
            Kind = AppLaunchKind.Executable,
            Target = target,
            Arguments = arguments ?? [],
            WorkingDirectory = workingDirectory,
        };
}

internal enum FakeChannelKind
{
    Executable,
    Shell,
    Packaged,
}

internal sealed record FakeLaunchCall(
    FakeChannelKind Kind,
    int ThreadId,
    string Target,
    IReadOnlyList<string>? Arguments,
    string? WorkingDirectory,
    AppLaunchKind? ShellKind,
    string? ActivationArgument);

internal sealed class FakeLaunchChannel : IWindowsLaunchChannel, IDisposable
{
    private readonly object _gate = new();
    private readonly List<FakeLaunchCall> _calls = [];
    private readonly SemaphoreSlim _callSignal = new(0);

    internal ManualResetEventSlim? ExecutableGate { get; set; }

    internal AppLaunchResult ExecutableResult { get; set; } = AppLaunchResult.Started(42);

    internal AppLaunchResult ShellResult { get; set; } = AppLaunchResult.Started(null);

    internal AppLaunchResult PackagedResult { get; set; } = AppLaunchResult.Started(null);

    internal IReadOnlyList<FakeLaunchCall> Calls
    {
        get
        {
            lock (_gate)
            {
                return _calls.ToArray();
            }
        }
    }

    public AppLaunchResult LaunchExecutable(ExecutableLaunchRequest request)
    {
        Record(new FakeLaunchCall(
            FakeChannelKind.Executable,
            Environment.CurrentManagedThreadId,
            request.Target,
            request.Arguments,
            request.WorkingDirectory,
            null,
            null));
        ExecutableGate?.Wait();
        return ExecutableResult;
    }

    public AppLaunchResult LaunchShell(AppLaunchKind kind, string target)
    {
        Record(new FakeLaunchCall(
            FakeChannelKind.Shell,
            Environment.CurrentManagedThreadId,
            target,
            null,
            null,
            kind,
            null));
        return ShellResult;
    }

    public AppLaunchResult LaunchPackaged(string appUserModelId, string? arguments)
    {
        Record(new FakeLaunchCall(
            FakeChannelKind.Packaged,
            Environment.CurrentManagedThreadId,
            appUserModelId,
            null,
            null,
            null,
            arguments));
        return PackagedResult;
    }

    internal async Task WaitForCallsAsync(int count)
    {
        while (Calls.Count < count)
        {
            await _callSignal.WaitAsync();
        }
    }

    public void Dispose()
    {
        _callSignal.Dispose();
    }

    private void Record(FakeLaunchCall call)
    {
        lock (_gate)
        {
            _calls.Add(call);
        }

        _callSignal.Release();
    }
}
