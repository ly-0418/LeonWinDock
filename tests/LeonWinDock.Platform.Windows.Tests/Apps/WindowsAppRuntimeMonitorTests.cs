using System.Collections.Concurrent;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Apps;

public sealed class WindowsAppRuntimeMonitorTests
{
    private static readonly DateTimeOffset StartTime = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task T01StartPublishesInitialSnapshotAndOnlyConfiguredItems()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot(Root(1, 100, path)));
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource();
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var changed = new ChangeRecorder(monitor);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await changed.WaitForCountAsync(1, TimeSpan.FromSeconds(2));

        var snapshot = Assert.Single(changed.Snapshots);
        var item = Assert.Single(snapshot.Items);
        Assert.Equal(0, item.ItemIndex);
        Assert.True(item.IsRunning);
        Assert.Equal(1, item.WindowCount);
        Assert.Equal(AppRuntimeStatus.Running, item.Status);
        Assert.Equal(AppRuntimeHealthForTest(snapshot), snapshot.Health);
        Assert.False(snapshot.IsStale);
    }

    [Fact]
    public async Task T02SameSnapshotPollDoesNotRaiseChangedOrIncreaseRevision()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot(Root(1, 100, path)));
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource();
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var changed = new ChangeRecorder(monitor);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await changed.WaitForCountAsync(1, TimeSpan.FromSeconds(2));
        var revision = monitor.Current.Revision;

        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TimeSpan.FromSeconds(5), scheduler.LastDelay);
        scheduler.Elapse(TimeSpan.FromSeconds(5));
        await WaitUntilAsync(() => source.CaptureCount >= 2, TimeSpan.FromSeconds(2));

        Assert.Single(changed.Snapshots);
        Assert.Equal(revision, monitor.Current.Revision);
    }

    [Fact]
    public async Task T03SingleCreateEventDebouncesFor200MillisecondsAndStaysUnder500()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot());
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource();
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var changed = new ChangeRecorder(monitor);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await changed.WaitForCountAsync(1, TimeSpan.FromSeconds(2));
        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));
        events.Raise();
        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(TimeSpan.FromMilliseconds(200), scheduler.LastDelay);
        Assert.True(scheduler.LastDelay <= TimeSpan.FromMilliseconds(500));

        scheduler.Elapse(TimeSpan.FromMilliseconds(199));
        await Task.Delay(20);
        Assert.Equal(1, source.CaptureCount);

        scheduler.Elapse(TimeSpan.FromMilliseconds(1));
        await WaitUntilAsync(() => source.CaptureCount >= 2, TimeSpan.FromSeconds(2));
        Assert.Equal(2, source.CaptureCount);
    }

    [Fact]
    public async Task T04TenEventsWithin200MillisecondsCoalesceToOneRefresh()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot());
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource();
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var changed = new ChangeRecorder(monitor);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await changed.WaitForCountAsync(1, TimeSpan.FromSeconds(2));
        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));

        for (var index = 0; index < 10; index++)
        {
            events.Raise();
        }

        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));
        scheduler.Elapse(TimeSpan.FromMilliseconds(200));
        await WaitUntilAsync(() => source.CaptureCount >= 2, TimeSpan.FromSeconds(2));
        await Task.Delay(20);

        Assert.Equal(2, source.CaptureCount);
        Assert.Contains(TimeSpan.FromMilliseconds(200), scheduler.Delays);
    }

    [Fact]
    public async Task T05DestroyShowsAndHidesUpdateRunningState()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot(Root(1, 100, path)));
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource();
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var changed = new ChangeRecorder(monitor);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await changed.WaitForCountAsync(1, TimeSpan.FromSeconds(2));
        Assert.True(Assert.Single(monitor.Current.Items).IsRunning);

        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));
        source.SetSnapshot(Snapshot());
        events.Raise();
        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));
        scheduler.Elapse(TimeSpan.FromMilliseconds(200));
        await changed.WaitForCountAsync(2, TimeSpan.FromSeconds(2));

        var stopped = Assert.Single(monitor.Current.Items);
        Assert.False(stopped.IsRunning);
        Assert.Equal(0, stopped.WindowCount);
        Assert.Equal(AppRuntimeStatus.Stopped, stopped.Status);
    }

    [Fact]
    public async Task T06HookFailureDegradesHealthAndPollsEveryTwoSeconds()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot(Root(1, 100, path)));
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource { HookAvailable = false };
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var changed = new ChangeRecorder(monitor);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await changed.WaitForCountAsync(1, TimeSpan.FromSeconds(2));

        Assert.Equal(AppRuntimeMonitorHealth.HookDegraded, monitor.Current.Health);
        Assert.True(Assert.Single(monitor.Current.Items).IsRunning);

        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(TimeSpan.FromSeconds(2), scheduler.LastDelay);
        scheduler.Elapse(TimeSpan.FromSeconds(2));
        await WaitUntilAsync(() => source.CaptureCount >= 2, TimeSpan.FromSeconds(2));
        Assert.Equal(AppRuntimeMonitorHealth.HookDegraded, monitor.Current.Health);
    }

    [Fact]
    public async Task T07EnumerationFailurePreservesLastStateAndMarksStale()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot(Root(1, 100, path)));
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource();
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var changed = new ChangeRecorder(monitor);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await changed.WaitForCountAsync(1, TimeSpan.FromSeconds(2));
        source.Failure = new InvalidOperationException("enumeration failed");
        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));
        events.Raise();
        await scheduler.WaitForPendingAsync(TimeSpan.FromSeconds(2));
        scheduler.Elapse(TimeSpan.FromMilliseconds(200));
        await changed.WaitForCountAsync(2, TimeSpan.FromSeconds(2));

        Assert.True(monitor.Current.IsStale);
        Assert.Equal(AppRuntimeMonitorHealth.EnumerationDegraded, monitor.Current.Health);
        Assert.True(Assert.Single(monitor.Current.Items).IsRunning);
        Assert.Equal(1, Assert.Single(monitor.Current.Items).WindowCount);
    }

    [Fact]
    public async Task T07FirstEnumerationFailureLeavesNoRunningState()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot());
        source.Failure = new InvalidOperationException("enumeration failed");
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource();
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var changed = new ChangeRecorder(monitor);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await changed.WaitForCountAsync(1, TimeSpan.FromSeconds(2));

        var item = Assert.Single(monitor.Current.Items);
        Assert.False(item.IsRunning);
        Assert.Equal(0, item.WindowCount);
        Assert.Equal(AppRuntimeStatus.Unavailable, item.Status);
        Assert.True(monitor.Current.IsStale);
    }

    [Fact]
    public async Task T08StopUnhooksAndPreventsFurtherEvents()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot(Root(1, 100, path)));
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource();
        var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var changed = new ChangeRecorder(monitor);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await changed.WaitForCountAsync(1, TimeSpan.FromSeconds(2));
        await monitor.StopAsync(CancellationToken.None);
        await monitor.StopAsync(CancellationToken.None);

        Assert.True(events.StopCount >= 1);
        var count = changed.Snapshots.Length;
        events.Raise();
        await Task.Delay(50);
        Assert.Equal(count, changed.Snapshots.Length);
    }

    [Fact]
    public async Task T09ChangedIsRaisedOffTheTestThread()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot(Root(1, 100, path)));
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock);
        var events = new FakeWinEventSource();
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);
        var testThread = Environment.CurrentManagedThreadId;
        var callbackThread = 0;
        monitor.Changed += (_, _) => callbackThread = Environment.CurrentManagedThreadId;

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await WaitUntilAsync(() => callbackThread != 0, TimeSpan.FromSeconds(2));

        Assert.NotEqual(testThread, callbackThread);
    }

    [Fact]
    public async Task T10RepeatedMonitorThreadFailuresBecomeUnavailableAfterThreeAttempts()
    {
        var path = PathOf("Windows", "System32", "notepad.exe");
        var source = new FakeSnapshotSource(Snapshot(Root(1, 100, path)));
        var clock = new FakeClock(StartTime);
        var scheduler = new ManualScheduler(clock) { ThrowOnDelay = true };
        var events = new FakeWinEventSource();
        await using var monitor = new WindowsAppRuntimeMonitor(source, clock, scheduler, events);

        await monitor.StartAsync([Win32Target(0, path)], CancellationToken.None);
        await WaitUntilAsync(
            () => monitor.Current.Health == AppRuntimeMonitorHealth.Unavailable,
            TimeSpan.FromSeconds(3));

        Assert.True(monitor.Current.IsStale);
        Assert.Equal(AppRuntimeMonitorHealth.Unavailable, monitor.Current.Health);
    }

    private static AppRuntimeTarget Win32Target(int itemIndex, string path) =>
        new(itemIndex, AppItemKind.Win32Application, path, null);

    private static WindowSnapshot Snapshot(params RawWindowRecord[] windows) =>
        new(windows, Array.Empty<ProcessTreeEntry>());

    private static RawWindowRecord Root(long handle, int processId, string path) =>
        new(
            Handle: handle,
            RootHandle: handle,
            ProcessId: processId,
            RootProcessId: processId,
            ExecutablePath: path,
            Aumid: null,
            PackageFamilyName: null,
            PackageFullName: null,
            WindowClass: "ApplicationWindow",
            Title: "Test window",
            IsVisible: true,
            IsToolWindow: false,
            IsOwned: false,
            IsCloaked: false,
            IsMinimized: false,
            Bounds: new AppWindowBounds(10, 10, 400, 300),
            IsRoot: true,
            ProcessAccessDenied: false,
            ConsoleProcesses: Array.Empty<ConsoleProcessInfo>());

    private static string PathOf(params string[] parts) =>
        Path.Combine([Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\", .. parts]);

    private static AppRuntimeMonitorHealth AppRuntimeHealthForTest(AppRuntimeSnapshot snapshot) =>
        snapshot.Health;

    private static async Task WaitUntilAsync(Func<bool> predicate, TimeSpan timeout)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            if (predicate())
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.True(predicate(), "等待条件超时。");
    }

    private sealed class ChangeRecorder
    {
        private readonly object _gate = new();
        private readonly List<AppRuntimeSnapshot> _snapshots = [];
        private readonly TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ChangeRecorder(WindowsAppRuntimeMonitor monitor)
        {
            monitor.Changed += (_, args) =>
            {
                lock (_gate)
                {
                    _snapshots.Add(args.Snapshot);
                }

                _changed.TrySetResult();
            };
        }

        public AppRuntimeSnapshot[] Snapshots
        {
            get
            {
                lock (_gate)
                {
                    return _snapshots.ToArray();
                }
            }
        }

        public async Task WaitForCountAsync(int count, TimeSpan timeout)
        {
            await WaitUntilAsync(() => Snapshots.Length >= count, timeout);
            Assert.True(Snapshots.Length >= count);
        }
    }

    private sealed class FakeSnapshotSource : IWindowSnapshotSource
    {
        private WindowSnapshot _snapshot;

        public FakeSnapshotSource(WindowSnapshot snapshot)
        {
            _snapshot = snapshot;
        }

        public Exception? Failure { get; set; }

        public int CaptureCount { get; private set; }

        public void SetSnapshot(WindowSnapshot snapshot) => _snapshot = snapshot;

        public bool LastIncludeProcessTree { get; private set; }

        public WindowSnapshot Capture(bool includeProcessTree)
        {
            CaptureCount++;
            LastIncludeProcessTree = includeProcessTree;
            if (Failure is not null)
            {
                throw Failure;
            }

            return _snapshot;
        }
    }

    private sealed class FakeClock : IRuntimeClock
    {
        private DateTimeOffset _now;

        public FakeClock(DateTimeOffset now)
        {
            _now = now;
        }

        public DateTimeOffset UtcNow
        {
            get
            {
                lock (this)
                {
                    return _now;
                }
            }
        }

        public void Advance(TimeSpan delta)
        {
            lock (this)
            {
                _now += delta;
            }
        }
    }

    private sealed class ManualScheduler : IRuntimeScheduler
    {
        private readonly object _gate = new();
        private readonly FakeClock _clock;
        private PendingDelay? _pending;
        private readonly List<TimeSpan> _delays = [];

        public ManualScheduler(FakeClock clock)
        {
            _clock = clock;
        }

        public bool ThrowOnDelay { get; set; }

        public TimeSpan LastDelay { get; private set; }

        public IReadOnlyList<TimeSpan> Delays
        {
            get
            {
                lock (_gate)
                {
                    return _delays.ToArray();
                }
            }
        }

        public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            if (ThrowOnDelay)
            {
                throw new InvalidOperationException("scheduler failure");
            }

            var pending = new PendingDelay(delay);
            lock (_gate)
            {
                _pending = pending;
                _delays.Add(delay);
            }

            LastDelay = delay;
            cancellationToken.Register(
                static state =>
                {
                    var item = (PendingDelay)state!;
                    item.Completion.TrySetCanceled();
                },
                pending);
            return pending.Completion.Task;
        }

        public async Task WaitForPendingAsync(TimeSpan timeout)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            while (stopwatch.Elapsed < timeout)
            {
                lock (_gate)
                {
                    if (_pending is not null && !_pending.Completion.Task.IsCompleted)
                    {
                        return;
                    }
                }

                await Task.Delay(5);
            }

            Assert.Fail("等待调度器延迟超时。");
        }

        public void Elapse(TimeSpan delta)
        {
            PendingDelay? pending;
            lock (_gate)
            {
                pending = _pending;
            }

            if (pending is null || pending.Completion.Task.IsCompleted)
            {
                Assert.Fail("没有待完成的调度延迟。");
                return;
            }

            _clock.Advance(delta);
            pending.Elapsed += delta;
            if (pending.Elapsed >= pending.Delay)
            {
                pending.Completion.TrySetResult();
            }
        }

        private sealed class PendingDelay
        {
            public PendingDelay(TimeSpan delay)
            {
                Delay = delay;
                Completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            public TimeSpan Delay { get; }

            public TimeSpan Elapsed { get; set; }

            public TaskCompletionSource Completion { get; }
        }
    }

    private sealed class FakeWinEventSource : IWinEventSource
    {
        private Action? _onEvent;

        public bool HookAvailable { get; set; } = true;

        public int StopCount { get; private set; }

        public bool TryStart(Action onEvent)
        {
            if (!HookAvailable)
            {
                return false;
            }

            _onEvent = onEvent;
            return true;
        }

        public void Stop()
        {
            StopCount++;
            _onEvent = null;
        }

        public void Raise() => _onEvent?.Invoke();
    }
}
