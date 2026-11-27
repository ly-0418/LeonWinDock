using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;
using LeonWinDock.Shell.Configuration;

namespace LeonWinDock.Shell.Tests.Configuration;

/// <summary>
/// 可脚本化的 Store 替身。测试不触碰真实用户配置目录，也不依赖 Platform.Windows 文件实现。
/// </summary>
internal sealed class FakeDockConfigurationStore : IDockConfigurationStore
{
    private readonly object _gate = new();
    private readonly Queue<DockConfigurationLoadResult> _loadResults = new();
    private readonly Queue<DockConfigurationSaveResult> _saveResults = new();
    private readonly List<long> _expectedRevisions = [];
    private readonly List<DockConfiguration?> _savedConfigurations = [];

    private int _loadCallCount;
    private int _saveCallCount;
    private int _activeSaves;
    private int _maxConcurrentSaves;
    private DockConfiguration? _diskConfiguration;
    private long _diskRevision;

    public Func<CancellationToken, Task<DockConfigurationLoadResult>>? LoadHandler { get; set; }

    public Func<DockConfiguration, long, CancellationToken, Task<DockConfigurationSaveResult>>?
        SaveHandler { get; set; }

    public TaskCompletionSource<bool> SaveStarted { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int LoadCallCount => Volatile.Read(ref _loadCallCount);

    public int SaveCallCount => Volatile.Read(ref _saveCallCount);

    public int MaxConcurrentSaves => Volatile.Read(ref _maxConcurrentSaves);

    public long CurrentRevision
    {
        get
        {
            lock (_gate)
            {
                return _diskRevision;
            }
        }
    }

    public DockConfiguration? CurrentConfiguration
    {
        get
        {
            lock (_gate)
            {
                return DockConfigurationSnapshot.Clone(_diskConfiguration);
            }
        }
    }

    public IReadOnlyList<long> ExpectedRevisions
    {
        get
        {
            lock (_gate)
            {
                return _expectedRevisions.ToArray();
            }
        }
    }

    public IReadOnlyList<DockConfiguration?> SavedConfigurations
    {
        get
        {
            lock (_gate)
            {
                return _savedConfigurations.ToArray();
            }
        }
    }

    public void EnqueueLoad(DockConfigurationLoadResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        lock (_gate)
        {
            _loadResults.Enqueue(result);
        }
    }

    public void EnqueueSave(DockConfigurationSaveResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        lock (_gate)
        {
            _saveResults.Enqueue(result);
        }
    }

    /// <summary>模拟协调器之外的另一个 Store 实例更新磁盘内容。</summary>
    public void SetDiskState(DockConfiguration configuration, long revision)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        lock (_gate)
        {
            _diskConfiguration = DockConfigurationSnapshot.Clone(configuration);
            _diskRevision = revision;
        }
    }

    public Task<DockConfigurationLoadResult> LoadAsync(CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _loadCallCount);

        DockConfigurationLoadResult? queuedResult = null;
        Func<CancellationToken, Task<DockConfigurationLoadResult>>? handler;
        lock (_gate)
        {
            if (_loadResults.Count > 0)
            {
                queuedResult = _loadResults.Dequeue();
            }

            handler = LoadHandler;
        }

        if (queuedResult is not null)
        {
            ApplyLoadedDiskState(queuedResult);
            return Task.FromResult(queuedResult);
        }

        if (handler is not null)
        {
            return handler(cancellationToken);
        }

        DockConfigurationLoadResult? diskResult;
        lock (_gate)
        {
            var diskConfiguration = _diskConfiguration;
            diskResult = diskConfiguration is null
                ? DockConfigurationLoadResult.NotFound()
                : DockConfigurationLoadResult.Loaded(
                    DockConfigurationSnapshot.Clone(diskConfiguration)!,
                    _diskRevision);
        }

        return Task.FromResult(diskResult);
    }

    public async Task<DockConfigurationSaveResult> SaveAsync(
        DockConfiguration configuration,
        long expectedRevision,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _saveCallCount);
        var active = Interlocked.Increment(ref _activeSaves);
        UpdateMaxConcurrentSaves(active);

        lock (_gate)
        {
            _expectedRevisions.Add(expectedRevision);
            _savedConfigurations.Add(DockConfigurationSnapshot.Clone(configuration));
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            DockConfigurationSaveResult? queuedResult = null;
            Func<DockConfiguration, long, CancellationToken, Task<DockConfigurationSaveResult>>?
                handler;
            lock (_gate)
            {
                if (_saveResults.Count > 0)
                {
                    queuedResult = _saveResults.Dequeue();
                }

                handler = SaveHandler;
            }

            SaveStarted.TrySetResult(true);

            if (queuedResult is not null)
            {
                ApplyScriptedSaveResult(configuration, queuedResult);
                return queuedResult;
            }

            if (handler is not null)
            {
                var handledResult = await handler(configuration, expectedRevision, cancellationToken)
                    .ConfigureAwait(false);
                ApplyScriptedSaveResult(configuration, handledResult);
                return handledResult;
            }

            lock (_gate)
            {
                if (expectedRevision != _diskRevision)
                {
                    return DockConfigurationSaveResult.RevisionConflict(_diskRevision);
                }

                _diskConfiguration = DockConfigurationSnapshot.Clone(configuration);
                _diskRevision = expectedRevision + 1;
                return DockConfigurationSaveResult.Saved(_diskRevision);
            }
        }
        finally
        {
            Interlocked.Decrement(ref _activeSaves);
        }
    }

    private void ApplyScriptedSaveResult(
        DockConfiguration configuration,
        DockConfigurationSaveResult result)
    {
        if (result.Status != DockConfigurationSaveStatus.Saved)
        {
            return;
        }

        lock (_gate)
        {
            _diskConfiguration = DockConfigurationSnapshot.Clone(configuration);
            _diskRevision = result.Revision;
        }
    }

    private void ApplyLoadedDiskState(DockConfigurationLoadResult result)
    {
        if (result.Configuration is null ||
            result.Status is not (
                DockConfigurationLoadStatus.Loaded
                or DockConfigurationLoadStatus.RecoveredFromBackup))
        {
            return;
        }

        lock (_gate)
        {
            _diskConfiguration = DockConfigurationSnapshot.Clone(result.Configuration);
            _diskRevision = result.Revision;
        }
    }

    private void UpdateMaxConcurrentSaves(int active)
    {
        var observed = Volatile.Read(ref _maxConcurrentSaves);
        while (active > observed)
        {
            var previous = Interlocked.CompareExchange(
                ref _maxConcurrentSaves,
                active,
                observed);
            if (previous == observed)
            {
                return;
            }

            observed = previous;
        }
    }
}
