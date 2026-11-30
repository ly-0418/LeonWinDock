using System.Threading;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Apps;

internal interface IRuntimeClock
{
    DateTimeOffset UtcNow { get; }
}

internal interface IRuntimeScheduler
{
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
}

internal interface IWinEventSource
{
    bool TryStart(Action onEvent);

    void Stop();
}

internal sealed class SystemRuntimeClock : IRuntimeClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

internal sealed class SystemRuntimeScheduler : IRuntimeScheduler
{
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) =>
        Task.Delay(delay, cancellationToken);
}

/// <summary>
/// Monitor 事实层：WinEvent 只置 dirty；refresh 串行执行；事件与轮询共用同一快照源。
/// 不依赖启动 PID，不接触 Dock/Shell/Composition。
/// </summary>
public sealed class WindowsAppRuntimeMonitor : IAppRuntimeMonitor
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan DebounceCap = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan HealthyPoll = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan HookDegradedPoll = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan[] EnumerationBackoff =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
    ];

    private readonly object _gate = new();
    private readonly IWindowSnapshotSource _snapshotSource;
    private readonly IRuntimeClock _clock;
    private readonly IRuntimeScheduler _scheduler;
    private readonly IWinEventSource _winEvents;

    private AppRuntimeSnapshot _current = AppRuntimeSnapshot.Empty;
    private IReadOnlyList<AppRuntimeTarget> _targets = Array.Empty<AppRuntimeTarget>();
    private CancellationTokenSource? _lifetime;
    private CancellationTokenSource? _wake;
    private Task? _loop;
    private bool _started;
    private bool _stopped;
    private bool _disposed;
    private bool _hasSnapshot;
    private bool _hookHealthy;
    private bool _includeProcessTree;
    private int _failureCount;
    private int _watchdogFailures;
    private int _dirty;
    private long _firstDirtyTicks;
    private long _lastDirtyTicks;
    private long _revision;

    public WindowsAppRuntimeMonitor()
        : this(
            new Win32WindowSnapshotSource(),
            new SystemRuntimeClock(),
            new SystemRuntimeScheduler(),
            new WinEventSource())
    {
    }

    internal WindowsAppRuntimeMonitor(
        IWindowSnapshotSource snapshotSource,
        IRuntimeClock clock,
        IRuntimeScheduler scheduler,
        IWinEventSource winEvents)
    {
        _snapshotSource = snapshotSource;
        _clock = clock;
        _scheduler = scheduler;
        _winEvents = winEvents;
    }

    public AppRuntimeSnapshot Current => Volatile.Read(ref _current);

    public event EventHandler<AppRuntimeSnapshotChangedEventArgs>? Changed;

    public Task StartAsync(IReadOnlyList<AppRuntimeTarget> targets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        var copy = ValidateTargets(targets);

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_started)
            {
                return Task.CompletedTask;
            }

            _started = true;
            _stopped = false;
            _targets = copy;
            _includeProcessTree = NeedsProcessTree(copy);
            _lifetime = new CancellationTokenSource();
            var token = _lifetime.Token;
            _loop = Task.Run(() => RunAsync(token), CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task? loop;
        CancellationTokenSource? lifetime;
        CancellationTokenSource? wake;
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            _stopped = true;
            lifetime = _lifetime;
            _lifetime = null;
            wake = _wake;
            _wake = null;
            loop = _loop;
            _loop = null;
        }

        wake?.Cancel();
        lifetime?.Cancel();
        _winEvents.Stop();

        if (loop is not null)
        {
            try
            {
                await loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // 正常停止路径。
            }
            catch (Exception)
            {
                // 停止不能把后台线程异常抛给调用方；watchdog 已在上层处理。
            }
        }

        _winEvents.Stop();
        wake?.Dispose();
        lifetime?.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        await StopAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private static AppRuntimeTarget[] ValidateTargets(IReadOnlyList<AppRuntimeTarget> targets)
    {
        var seen = new HashSet<int>();
        var copy = new AppRuntimeTarget[targets.Count];
        for (var index = 0; index < targets.Count; index++)
        {
            var target = targets[index];
            if (target is null)
            {
                throw new ArgumentException("target 不能为 null", nameof(targets));
            }

            if (target.ItemIndex < 0 || !seen.Add(target.ItemIndex))
            {
                throw new ArgumentException("target ItemIndex 必须非负且唯一", nameof(targets));
            }

            copy[index] = target;
        }

        return copy;
    }

    private static bool NeedsProcessTree(IReadOnlyList<AppRuntimeTarget> targets)
    {
        foreach (var target in targets)
        {
            if (target.LaunchTarget is not null
                && string.Equals(
                    Path.GetFileName(target.LaunchTarget.TrimEnd('\\')),
                    "cmd.exe",
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var watchdogFailures = 0;
        while (!cancellationToken.IsCancellationRequested && watchdogFailures < 3)
        {
            try
            {
                await RunCoreAsync(cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                watchdogFailures++;
                _watchdogFailures = watchdogFailures;
                if (watchdogFailures >= 3)
                {
                    PublishUnavailable();
                    return;
                }

                try
                {
                    await _scheduler.DelayAsync(WatchdogBackoff(watchdogFailures), cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception)
                {
                    // 下一轮 watchdog 继续计数。
                }
            }
        }
    }

    private async Task RunCoreAsync(CancellationToken cancellationToken)
    {
        var hookStarted = false;
        try
        {
            hookStarted = _winEvents.TryStart(OnWinEvent);
        }
        catch (Exception)
        {
            hookStarted = false;
        }

        _hookHealthy = hookStarted;
        Refresh(cancellationToken);

        while (!cancellationToken.IsCancellationRequested)
        {
            var delay = ComputeNextDelay();
            await WaitForWakeAsync(delay, cancellationToken).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            // 事件可能在 5 s 轮询等待期间唤醒；必须按“最后一次事件 + 200 ms /
            // 首批事件 + 500 ms”重新等待，不能把轮询唤醒当成静默窗口已满。
            if (Volatile.Read(ref _dirty) != 0)
            {
                var remaining = ComputeNextDelay();
                if (remaining > TimeSpan.FromMilliseconds(1))
                {
                    continue;
                }
            }

            var hadDirty = Interlocked.Exchange(ref _dirty, 0) != 0;
            if (hadDirty)
            {
                Interlocked.Exchange(ref _firstDirtyTicks, 0);
                Interlocked.Exchange(ref _lastDirtyTicks, 0);
            }

            Refresh(cancellationToken);
        }
    }

    private async Task WaitForWakeAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        using var wake = new CancellationTokenSource();
        lock (_gate)
        {
            _wake = wake;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, wake.Token);
        try
        {
            await _scheduler.DelayAsync(delay, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // 事件只负责唤醒；下一轮重新计算 200 ms 静默/500 ms 上限。
        }
        finally
        {
            lock (_gate)
            {
                if (_wake == wake)
                {
                    _wake = null;
                }
            }
        }
    }

    private TimeSpan ComputeNextDelay()
    {
        var now = _clock.UtcNow;
        if (Volatile.Read(ref _dirty) != 0)
        {
            var firstTicks = Interlocked.Read(ref _firstDirtyTicks);
            var lastTicks = Interlocked.Read(ref _lastDirtyTicks);
            var first = firstTicks > 0
                ? new DateTimeOffset(firstTicks, TimeSpan.Zero)
                : now;
            var last = lastTicks > 0
                ? new DateTimeOffset(lastTicks, TimeSpan.Zero)
                : now;
            var quietUntil = last + Debounce;
            var capUntil = first + DebounceCap;
            var until = quietUntil < capUntil ? quietUntil : capUntil;
            var remaining = until - now;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.FromMilliseconds(1);
        }

        if (_failureCount > 0)
        {
            return EnumerationBackoff[Math.Min(_failureCount - 1, EnumerationBackoff.Length - 1)];
        }

        return _hookHealthy ? HealthyPoll : HookDegradedPoll;
    }

    private void Refresh(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WindowSnapshot? snapshot;
        try
        {
            snapshot = _snapshotSource.Capture(_includeProcessTree);
        }
        catch (Exception)
        {
            _failureCount++;
            PublishFailure();
            return;
        }

        _failureCount = 0;
        var observedAt = _clock.UtcNow;
        var items = WindowIdentityResolver.Resolve(_targets, snapshot, 0, observedAt);
        var health = _hookHealthy
            ? AppRuntimeMonitorHealth.Healthy
            : AppRuntimeMonitorHealth.HookDegraded;
        Publish(new AppRuntimeSnapshot(
            Items: items,
            Revision: 0,
            ObservedAt: observedAt,
            IsStale: false,
            Health: health));
    }

    private void PublishFailure()
    {
        var observedAt = _clock.UtcNow;
        if (!_hasSnapshot)
        {
            var items = _targets
                .Select(target => new AppRuntimeItemState(
                    ItemIndex: target.ItemIndex,
                    IsRunning: false,
                    WindowCount: 0,
                    Windows: Array.Empty<AppRuntimeWindow>(),
                    Status: AppRuntimeStatus.Unavailable,
                    Revision: 0,
                    ObservedAt: observedAt))
                .ToArray();
            Publish(new AppRuntimeSnapshot(
                Items: items,
                Revision: 0,
                ObservedAt: observedAt,
                IsStale: true,
                Health: AppRuntimeMonitorHealth.EnumerationDegraded));
            return;
        }

        var previous = Current;
        Publish(previous with
        {
            ObservedAt = observedAt,
            IsStale = true,
            Health = AppRuntimeMonitorHealth.EnumerationDegraded,
        });
    }

    private void PublishUnavailable()
    {
        var observedAt = _clock.UtcNow;
        if (!_hasSnapshot)
        {
            var items = _targets
                .Select(target => new AppRuntimeItemState(
                    ItemIndex: target.ItemIndex,
                    IsRunning: false,
                    WindowCount: 0,
                    Windows: Array.Empty<AppRuntimeWindow>(),
                    Status: AppRuntimeStatus.Unavailable,
                    Revision: 0,
                    ObservedAt: observedAt))
                .ToArray();
            Publish(new AppRuntimeSnapshot(
                Items: items,
                Revision: 0,
                ObservedAt: observedAt,
                IsStale: true,
                Health: AppRuntimeMonitorHealth.Unavailable));
            return;
        }

        var previous = Current;
        Publish(previous with
        {
            ObservedAt = observedAt,
            IsStale = true,
            Health = AppRuntimeMonitorHealth.Unavailable,
        });
    }

    private void Publish(AppRuntimeSnapshot next)
    {
        var previous = Volatile.Read(ref _current);
        var changed = !Equivalent(previous, next);
        _hasSnapshot = true;
        if (!changed)
        {
            return;
        }

        var revision = Interlocked.Increment(ref _revision);
        var items = next.Items
            .Select(item => item with { Revision = revision })
            .ToArray();
        var published = next with
        {
            Items = items,
            Revision = revision,
        };
        Volatile.Write(ref _current, published);

        var handler = Changed;
        if (handler is null)
        {
            return;
        }

        try
        {
            handler(this, new AppRuntimeSnapshotChangedEventArgs(published));
        }
        catch (Exception)
        {
            // 订阅方异常不能杀死 monitor 线程；watchdog 只处理 monitor 自身异常。
        }
    }

    private static bool Equivalent(AppRuntimeSnapshot left, AppRuntimeSnapshot right)
    {
        if (left.IsStale != right.IsStale
            || left.Health != right.Health
            || left.Items.Count != right.Items.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Items.Count; index++)
        {
            var leftItem = left.Items[index];
            var rightItem = right.Items[index];
            if (leftItem.ItemIndex != rightItem.ItemIndex
                || leftItem.IsRunning != rightItem.IsRunning
                || leftItem.WindowCount != rightItem.WindowCount
                || leftItem.Status != rightItem.Status)
            {
                return false;
            }
        }

        return true;
    }

    private static TimeSpan WatchdogBackoff(int failure)
    {
        var seconds = failure switch
        {
            1 => 1,
            2 => 2,
            _ => 4,
        };
        return TimeSpan.FromSeconds(seconds);
    }

    private void OnWinEvent()
    {
        var now = _clock.UtcNow;
        if (Interlocked.CompareExchange(ref _dirty, 1, 0) == 0)
        {
            Interlocked.Exchange(ref _firstDirtyTicks, now.UtcDateTime.Ticks);
        }

        Interlocked.Exchange(ref _lastDirtyTicks, now.UtcDateTime.Ticks);

        CancellationTokenSource? wake;
        lock (_gate)
        {
            wake = _wake;
        }

        if (wake is not null)
        {
            try
            {
                wake.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 停止与事件回调的既存竞态。
            }
        }
    }
}

internal sealed class WinEventSource : IWinEventSource, IDisposable
{
    private readonly object _gate = new();
    private Thread? _thread;
    private ManualResetEventSlim? _ready;
    private NativeMethods.WinEventProc? _callback;
    private Action? _onEvent;
    private nint[] _hooks = [];
    private volatile bool _running;
    private uint _threadId;

    public bool TryStart(Action onEvent)
    {
        lock (_gate)
        {
            if (_thread is not null)
            {
                return _hooks.Length > 0;
            }

            _onEvent = onEvent;
            _ready = new ManualResetEventSlim(false);
            _running = true;
            _thread = new Thread(ThreadMain)
            {
                IsBackground = true,
                Name = "LeonWinDock.AppRuntimeMonitor.WinEvent",
            };
            _thread.Start();
        }

        var ready = _ready;
        var installed = ready is not null && ready.Wait(TimeSpan.FromSeconds(3));
        return installed && Volatile.Read(ref _hooks).Length > 0;
    }

    public void Stop()
    {
        Thread? thread;
        ManualResetEventSlim? ready;
        lock (_gate)
        {
            _running = false;
            thread = _thread;
            ready = _ready;
        }

        if (thread is not null)
        {
            var threadId = _threadId;
            if (threadId != 0)
            {
                NativeMethods.PostThreadMessage(threadId, NativeMethods.WmQuit, 0, 0);
            }

            thread.Join(TimeSpan.FromSeconds(3));
        }

        lock (_gate)
        {
            _thread = null;
            _ready = null;
            _onEvent = null;
        }

        ready?.Dispose();
    }

    public void Dispose() => Stop();

    private void ThreadMain()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        NativeMethods.PeekMessage(out _, 0, 0, 0, NativeMethods.PmNoRemove);
        _callback = OnWinEvent;
        var hooks = new List<nint>(5);
        try
        {
            foreach (var eventType in new[]
                     {
                         NativeMethods.EventObjectCreate,
                         NativeMethods.EventObjectDestroy,
                         NativeMethods.EventObjectShow,
                         NativeMethods.EventObjectHide,
                         NativeMethods.EventObjectParentChange,
                     })
            {
                var hook = NativeMethods.SetWinEventHook(
                    eventType,
                    eventType,
                    0,
                    _callback,
                    0,
                    0,
                    NativeMethods.WineventOutofcontext | NativeMethods.WineventSkipownprocess);
                if (hook != 0)
                {
                    hooks.Add(hook);
                }
            }

            _hooks = hooks.ToArray();
            _ready?.Set();

            while (_running)
            {
                var result = NativeMethods.GetMessage(out var message, 0, 0, 0);
                if (result <= 0)
                {
                    break;
                }

                NativeMethods.TranslateMessage(ref message);
                NativeMethods.DispatchMessage(ref message);
            }
        }
        finally
        {
            foreach (var hook in hooks)
            {
                NativeMethods.UnhookWinEvent(hook);
            }

            _hooks = [];
            _ready?.Set();
        }
    }

    private void OnWinEvent(
        nint hook,
        uint eventType,
        nint window,
        int objectId,
        int childId,
        uint eventThread,
        uint eventTime)
    {
        if (window == 0 || objectId != NativeMethods.ObjidWindow || childId != NativeMethods.ChildidSelf)
        {
            return;
        }

        Action? callback;
        lock (_gate)
        {
            callback = _onEvent;
        }

        if (callback is null)
        {
            return;
        }

        try
        {
            callback();
        }
        catch (Exception)
        {
            // 回调只置 dirty，不允许异常穿过 Win32 消息循环。
        }
    }
}
