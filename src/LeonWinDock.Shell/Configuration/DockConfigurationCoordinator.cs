using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;
using LeonWinDock.Core.Diagnostics;

namespace LeonWinDock.Shell.Configuration;

/// <summary>
/// Shell 唯一配置生命周期协调者。Store、当前配置、Revision、保存串行化和状态所有权都集中在这里。
/// 该类型不执行 JSON 或文件操作，全部文件语义通过 IDockConfigurationStore 完成。
/// </summary>
internal sealed class DockConfigurationCoordinator : IAsyncDisposable
{
    private const string LogCategory = "Configuration";

    private readonly IDockConfigurationStore _store;
    private readonly ILogSink? _log;
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly CancellationTokenSource _lifetimeCancellation = new();

    private ShellConfigurationState _state = ShellConfigurationState.NotInitialized;
    private int _disposed;

    internal DockConfigurationCoordinator(
        IDockConfigurationStore store,
        ILogSink? log = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _log = log;
    }

    /// <summary>当前状态的安全副本；调用方不能通过修改返回的集合影响协调器状态。</summary>
    internal ShellConfigurationState State =>
        Volatile.Read(ref _state).WithPublicCopies();

    internal bool IsInitialized => Volatile.Read(ref _state).IsInitialized;

    /// <summary>
    /// 启动时加载配置。Loaded、RecoveredFromBackup 直接接受；NotFound 创建合法的空配置并以 Revision 0 首次保存；
    /// 其余状态明确失败，不会自动创建空配置覆盖磁盘内容。
    /// </summary>
    internal async Task<ShellConfigurationState> InitializeAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();

        using var linkedCancellation = CreateLinkedCancellation(cancellationToken);
        await _operationGate.WaitAsync(linkedCancellation.Token).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();

            if (_state.IsInitialized)
            {
                return State;
            }

            var loadResult = await _store.LoadAsync(linkedCancellation.Token).ConfigureAwait(false);
            switch (loadResult.Status)
            {
                case DockConfigurationLoadStatus.Loaded:
                    SetState(CreateInitializedState(
                        loadResult,
                        ShellConfigurationStatus.Loaded,
                        hasRevisionConflict: false,
                        lastSaveStatus: null));
                    break;

                case DockConfigurationLoadStatus.RecoveredFromBackup:
                    SetState(CreateInitializedState(
                        loadResult,
                        ShellConfigurationStatus.RecoveredFromBackup,
                        hasRevisionConflict: false,
                        lastSaveStatus: null));
                    break;

                case DockConfigurationLoadStatus.NotFound:
                    await CreateDefaultConfigurationAsync(linkedCancellation.Token).ConfigureAwait(false);
                    break;

                case DockConfigurationLoadStatus.Invalid:
                    SetState(CreateLoadFailureState(
                        loadResult,
                        ShellConfigurationStatus.Invalid,
                        hasRevisionConflict: false,
                        lastSaveStatus: null));
                    break;

                case DockConfigurationLoadStatus.UnsupportedSchemaVersion:
                    SetState(CreateLoadFailureState(
                        loadResult,
                        ShellConfigurationStatus.UnsupportedSchemaVersion,
                        hasRevisionConflict: false,
                        lastSaveStatus: null));
                    break;

                case DockConfigurationLoadStatus.UnsupportedEnvelopeVersion:
                    SetState(CreateLoadFailureState(
                        loadResult,
                        ShellConfigurationStatus.UnsupportedEnvelopeVersion,
                        hasRevisionConflict: false,
                        lastSaveStatus: null));
                    break;

                case DockConfigurationLoadStatus.Failed:
                    SetState(CreateLoadFailureState(
                        loadResult,
                        ShellConfigurationStatus.Failed,
                        hasRevisionConflict: false,
                        lastSaveStatus: null));
                    break;

                default:
                    SetState(CreateFailureState(
                        ShellConfigurationStatus.Failed,
                        new DockConfigurationStoreError(
                            ShellConfigurationErrorCodes.UnexpectedLoadStatus,
                            $"未知的加载状态：{loadResult.Status}。"),
                        loadStatus: loadResult.Status,
                        hasRevisionConflict: false,
                        lastSaveStatus: null));
                    break;
            }

            LogState("配置初始化");
            return State;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>
    /// 从磁盘重新加载并更新 Shell 当前状态。NotFound 在 Reload 中不会自动创建默认配置。
    /// </summary>
    internal async Task<DockConfigurationLoadResult> ReloadAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();

        using var linkedCancellation = CreateLinkedCancellation(cancellationToken);
        await _operationGate.WaitAsync(linkedCancellation.Token).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();

            var current = _state;
            var loadResult = await _store.LoadAsync(linkedCancellation.Token).ConfigureAwait(false);
            ApplyLoadResult(
                loadResult,
                hasRevisionConflict: current.HasRevisionConflict,
                lastSaveStatus: current.LastSaveStatus);
            LogState("配置重新加载");
            return loadResult;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>
    /// Shell 唯一的配置保存入口。调用方必须传入完整配置和构建该配置时的 baseRevision；
    /// 协调器在进入异步等待前建立防御性快照。
    /// </summary>
    /// <param name="configuration">基于调用方捕获的 State.Configuration 构建的完整配置。</param>
    /// <param name="baseRevision">
    /// 调用方捕获与 configuration 同一份 State 快照时得到的 Revision；不能在保存时临时读取当前 Revision。
    /// </param>
    /// <param name="cancellationToken">取消标记。</param>
    internal async Task<ShellConfigurationSaveResult> SaveAsync(
        DockConfiguration configuration,
        long baseRevision,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();

        // 在调用线程上先建立稳定快照，避免等待保存串行化期间调用方修改集合。
        var snapshot = DockConfigurationSnapshot.Clone(configuration);
        var validationErrors = DockConfigurationValidator.Validate(snapshot);

        using var linkedCancellation = CreateLinkedCancellation(cancellationToken);
        await _operationGate.WaitAsync(linkedCancellation.Token).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();

            var current = _state;
            if (!current.IsInitialized || current.Configuration is null)
            {
                return CreateSaveResult(
                    ShellConfigurationSaveStatus.NotInitialized,
                    current,
                    storeStatus: null,
                    error: new DockConfigurationStoreError(
                        ShellConfigurationErrorCodes.NotInitialized,
                        "配置协调器尚未成功初始化，不能保存。"))
                    .WithPublicCopies();
            }

            if (baseRevision != current.Revision)
            {
                Log(
                    $"本地 RevisionConflict：baseRevision={baseRevision}，当前 Revision={current.Revision}，"
                    + "不提交 Store。",
                    LogLevel.Warning);
                return await HandleRevisionConflictAsync(
                    DockConfigurationSaveResult.RevisionConflict(current.Revision),
                    linkedCancellation.Token,
                    localConflict: true).ConfigureAwait(false);
            }

            if (validationErrors.Count > 0)
            {
                SetState(current with
                {
                    LastSaveStatus = DockConfigurationSaveStatus.ValidationFailed,
                    ValidationErrors = validationErrors.ToArray(),
                    Error = null,
                });

                return CreateSaveResult(
                    ShellConfigurationSaveStatus.ValidationFailed,
                    _state,
                    storeStatus: DockConfigurationSaveStatus.ValidationFailed,
                    error: null,
                    validationErrors: validationErrors)
                    .WithPublicCopies();
            }

            var saveResult = await _store.SaveAsync(
                snapshot!,
                baseRevision,
                linkedCancellation.Token).ConfigureAwait(false);

            switch (saveResult.Status)
            {
                case DockConfigurationSaveStatus.Saved:
                    SetState(current with
                    {
                        Configuration = snapshot,
                        Revision = saveResult.Revision,
                        LastSaveStatus = DockConfigurationSaveStatus.Saved,
                        HasRevisionConflict = false,
                        ValidationErrors = [],
                        Error = null,
                    });
                    Log($"配置已保存，Revision={saveResult.Revision}。", LogLevel.Information);
                    return CreateSaveResult(
                        ShellConfigurationSaveStatus.Saved,
                        _state,
                        storeStatus: saveResult.Status,
                        error: null)
                        .WithPublicCopies();

                case DockConfigurationSaveStatus.RevisionConflict:
                    return await HandleRevisionConflictAsync(saveResult, linkedCancellation.Token)
                        .ConfigureAwait(false);

                case DockConfigurationSaveStatus.ValidationFailed:
                    SetState(current with
                    {
                        LastSaveStatus = saveResult.Status,
                        ValidationErrors = saveResult.ValidationErrors.ToArray(),
                        Error = null,
                    });
                    Log("配置保存验证失败，当前配置和 Revision 保持不变。", LogLevel.Warning);
                    return CreateSaveResult(
                        ShellConfigurationSaveStatus.ValidationFailed,
                        _state,
                        storeStatus: saveResult.Status,
                        error: null,
                        validationErrors: saveResult.ValidationErrors)
                        .WithPublicCopies();

                case DockConfigurationSaveStatus.UnsupportedSchemaVersion:
                case DockConfigurationSaveStatus.UnsupportedEnvelopeVersion:
                case DockConfigurationSaveStatus.Failed:
                    SetState(current with
                    {
                        LastSaveStatus = saveResult.Status,
                        ValidationErrors = [],
                        Error = saveResult.Error,
                    });
                    Log(
                        $"配置保存失败：{saveResult.Status}，错误 {saveResult.Error?.Code ?? "UNKNOWN"}。",
                        LogLevel.Error);
                    return CreateSaveResult(
                        MapStoreSaveStatus(saveResult.Status),
                        _state,
                        storeStatus: saveResult.Status,
                        error: saveResult.Error)
                        .WithPublicCopies();

                default:
                    var unexpectedError = new DockConfigurationStoreError(
                        ShellConfigurationErrorCodes.UnexpectedSaveStatus,
                        $"未知的保存状态：{saveResult.Status}。");
                    SetState(current with
                    {
                        LastSaveStatus = DockConfigurationSaveStatus.Failed,
                        ValidationErrors = [],
                        Error = unexpectedError,
                    });
                    Log($"配置保存返回未知状态：{saveResult.Status}。", LogLevel.Error);
                    return CreateSaveResult(
                        ShellConfigurationSaveStatus.Failed,
                        _state,
                        storeStatus: saveResult.Status,
                        error: unexpectedError)
                        .WithPublicCopies();
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>取消尚未完成的配置操作并等待串行化闸门；重复调用不会抛出异常。</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _lifetimeCancellation.Cancel();
        try
        {
            await _operationGate.WaitAsync().ConfigureAwait(false);
            _operationGate.Release();
        }
        finally
        {
            _lifetimeCancellation.Dispose();
        }
    }

    private async Task CreateDefaultConfigurationAsync(CancellationToken cancellationToken)
    {
        var defaultConfiguration = DockConfigurationSnapshot.CreateEmpty();
        var saveResult = await _store.SaveAsync(
            defaultConfiguration,
            expectedRevision: 0,
            cancellationToken).ConfigureAwait(false);

        switch (saveResult.Status)
        {
            case DockConfigurationSaveStatus.Saved:
                SetState(new ShellConfigurationState
                {
                    Status = ShellConfigurationStatus.DefaultCreated,
                    Configuration = DockConfigurationSnapshot.Clone(defaultConfiguration),
                    Revision = saveResult.Revision,
                    LastLoadStatus = DockConfigurationLoadStatus.NotFound,
                    LastSaveStatus = DockConfigurationSaveStatus.Saved,
                    HasRevisionConflict = false,
                    ValidationErrors = [],
                    Error = null,
                });
                Log($"首次运行配置已创建，Revision={saveResult.Revision}。", LogLevel.Information);
                return;

            case DockConfigurationSaveStatus.RevisionConflict:
                SetState(new ShellConfigurationState
                {
                    Status = ShellConfigurationStatus.NotInitialized,
                    Configuration = null,
                    Revision = 0,
                    LastLoadStatus = DockConfigurationLoadStatus.NotFound,
                    LastSaveStatus = DockConfigurationSaveStatus.RevisionConflict,
                    HasRevisionConflict = true,
                    ValidationErrors = [],
                    Error = saveResult.Error,
                });
                Log("首次保存发生 RevisionConflict，不重试 Revision 0，重新加载磁盘配置。", LogLevel.Warning);

                var reloadResult = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
                ApplyLoadResult(
                    reloadResult,
                    hasRevisionConflict: true,
                    lastSaveStatus: DockConfigurationSaveStatus.RevisionConflict);

                if (!_state.IsInitialized && _state.Status == ShellConfigurationStatus.NotInitialized)
                {
                    SetState(CreateFailureState(
                        ShellConfigurationStatus.Failed,
                        new DockConfigurationStoreError(
                            ShellConfigurationErrorCodes.InitialSaveConflictReloadNotFound,
                            "首次保存冲突后重新加载仍未找到可用配置。"),
                        loadStatus: reloadResult.Status,
                        hasRevisionConflict: true,
                        lastSaveStatus: DockConfigurationSaveStatus.RevisionConflict,
                        validationErrors: reloadResult.ValidationErrors));
                }

                LogState("首次保存冲突后重新加载");
                return;

            case DockConfigurationSaveStatus.ValidationFailed:
                SetState(CreateFailureState(
                    ShellConfigurationStatus.Failed,
                    new DockConfigurationStoreError(
                        ShellConfigurationErrorCodes.InitialSaveValidationFailed,
                        "首次运行空配置未通过 Store 验证。"),
                    loadStatus: DockConfigurationLoadStatus.NotFound,
                    hasRevisionConflict: false,
                    lastSaveStatus: saveResult.Status,
                    validationErrors: saveResult.ValidationErrors));
                Log("首次运行空配置未通过 Store 验证，初始化失败。", LogLevel.Error);
                return;

            case DockConfigurationSaveStatus.UnsupportedSchemaVersion:
            case DockConfigurationSaveStatus.UnsupportedEnvelopeVersion:
            case DockConfigurationSaveStatus.Failed:
                SetState(CreateFailureState(
                    ShellConfigurationStatus.Failed,
                    saveResult.Error ?? new DockConfigurationStoreError(
                        ShellConfigurationErrorCodes.InitialSaveFailed,
                        $"首次保存失败：{saveResult.Status}。"),
                    loadStatus: DockConfigurationLoadStatus.NotFound,
                    hasRevisionConflict: false,
                    lastSaveStatus: saveResult.Status,
                    validationErrors: saveResult.ValidationErrors));
                Log(
                    $"首次运行配置保存失败：{saveResult.Status}，错误 {saveResult.Error?.Code ?? "UNKNOWN"}。",
                    LogLevel.Error);
                return;

            default:
                SetState(CreateFailureState(
                    ShellConfigurationStatus.Failed,
                    new DockConfigurationStoreError(
                        ShellConfigurationErrorCodes.UnexpectedSaveStatus,
                        $"首次保存返回未知状态：{saveResult.Status}。"),
                    loadStatus: DockConfigurationLoadStatus.NotFound,
                    hasRevisionConflict: false,
                    lastSaveStatus: saveResult.Status,
                    validationErrors: []));
                Log($"首次保存返回未知状态：{saveResult.Status}。", LogLevel.Error);
                return;
        }
    }

    private async Task<ShellConfigurationSaveResult> HandleRevisionConflictAsync(
        DockConfigurationSaveResult saveResult,
        CancellationToken cancellationToken,
        bool localConflict = false)
    {
        SetState(_state with
        {
            LastSaveStatus = DockConfigurationSaveStatus.RevisionConflict,
            HasRevisionConflict = true,
            ValidationErrors = [],
            Error = saveResult.Error,
        });

        if (!localConflict)
        {
            Log(
                $"保存发生 RevisionConflict，磁盘 Revision={saveResult.Revision}，重新加载最新配置。",
                LogLevel.Warning);
        }

        var reloadResult = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        ApplyLoadResult(
            reloadResult,
            hasRevisionConflict: true,
            lastSaveStatus: DockConfigurationSaveStatus.RevisionConflict);
        LogState("RevisionConflict 后重新加载");

        return CreateSaveResult(
            ShellConfigurationSaveStatus.RevisionConflict,
            _state,
            storeStatus: localConflict ? null : saveResult.Status,
            error: saveResult.Error,
            reloadResult: reloadResult)
            .WithPublicCopies();
    }

    private void ApplyLoadResult(
        DockConfigurationLoadResult loadResult,
        bool hasRevisionConflict,
        DockConfigurationSaveStatus? lastSaveStatus)
    {
        switch (loadResult.Status)
        {
            case DockConfigurationLoadStatus.Loaded:
                SetState(CreateInitializedState(
                    loadResult,
                    ShellConfigurationStatus.Loaded,
                    hasRevisionConflict,
                    lastSaveStatus));
                break;

            case DockConfigurationLoadStatus.RecoveredFromBackup:
                SetState(CreateInitializedState(
                    loadResult,
                    ShellConfigurationStatus.RecoveredFromBackup,
                    hasRevisionConflict,
                    lastSaveStatus));
                break;

            case DockConfigurationLoadStatus.NotFound:
                SetState(new ShellConfigurationState
                {
                    Status = ShellConfigurationStatus.NotInitialized,
                    Configuration = null,
                    Revision = 0,
                    LastLoadStatus = DockConfigurationLoadStatus.NotFound,
                    LastSaveStatus = lastSaveStatus,
                    HasRevisionConflict = hasRevisionConflict,
                    ValidationErrors = [],
                    Error = null,
                });
                break;

            case DockConfigurationLoadStatus.Invalid:
                SetState(CreateLoadFailureState(
                    loadResult,
                    ShellConfigurationStatus.Invalid,
                    hasRevisionConflict,
                    lastSaveStatus));
                break;

            case DockConfigurationLoadStatus.UnsupportedSchemaVersion:
                SetState(CreateLoadFailureState(
                    loadResult,
                    ShellConfigurationStatus.UnsupportedSchemaVersion,
                    hasRevisionConflict,
                    lastSaveStatus));
                break;

            case DockConfigurationLoadStatus.UnsupportedEnvelopeVersion:
                SetState(CreateLoadFailureState(
                    loadResult,
                    ShellConfigurationStatus.UnsupportedEnvelopeVersion,
                    hasRevisionConflict,
                    lastSaveStatus));
                break;

            case DockConfigurationLoadStatus.Failed:
                SetState(CreateLoadFailureState(
                    loadResult,
                    ShellConfigurationStatus.Failed,
                    hasRevisionConflict,
                    lastSaveStatus));
                break;

            default:
                SetState(CreateFailureState(
                    ShellConfigurationStatus.Failed,
                    new DockConfigurationStoreError(
                        ShellConfigurationErrorCodes.UnexpectedLoadStatus,
                        $"未知的加载状态：{loadResult.Status}。"),
                    loadStatus: loadResult.Status,
                    hasRevisionConflict: hasRevisionConflict,
                    lastSaveStatus: lastSaveStatus));
                break;
        }
    }

    private static ShellConfigurationState CreateInitializedState(
        DockConfigurationLoadResult loadResult,
        ShellConfigurationStatus status,
        bool hasRevisionConflict,
        DockConfigurationSaveStatus? lastSaveStatus)
    {
        if (loadResult.Configuration is null)
        {
            return CreateFailureState(
                ShellConfigurationStatus.Failed,
                new DockConfigurationStoreError(
                    ShellConfigurationErrorCodes.UnexpectedLoadStatus,
                    "成功加载结果没有配置对象。"),
                loadStatus: loadResult.Status,
                hasRevisionConflict: hasRevisionConflict,
                lastSaveStatus: lastSaveStatus);
        }

        return new ShellConfigurationState
        {
            Status = status,
            Configuration = DockConfigurationSnapshot.Clone(loadResult.Configuration),
            Revision = loadResult.Revision,
            LastLoadStatus = loadResult.Status,
            LastSaveStatus = lastSaveStatus,
            HasRevisionConflict = hasRevisionConflict,
            ValidationErrors = [],
            Error = null,
        };
    }

    private static ShellConfigurationState CreateLoadFailureState(
        DockConfigurationLoadResult loadResult,
        ShellConfigurationStatus status,
        bool hasRevisionConflict,
        DockConfigurationSaveStatus? lastSaveStatus) =>
        CreateFailureState(
            status,
            loadResult.Error,
            loadStatus: loadResult.Status,
            hasRevisionConflict: hasRevisionConflict,
            lastSaveStatus: lastSaveStatus,
            validationErrors: loadResult.ValidationErrors);

    private static ShellConfigurationState CreateFailureState(
        ShellConfigurationStatus status,
        DockConfigurationStoreError? error,
        DockConfigurationLoadStatus loadStatus,
        bool hasRevisionConflict,
        DockConfigurationSaveStatus? lastSaveStatus,
        IReadOnlyList<DockConfigurationValidationError>? validationErrors = null) =>
        new()
        {
            Status = status,
            Configuration = null,
            Revision = 0,
            LastLoadStatus = loadStatus,
            LastSaveStatus = lastSaveStatus,
            HasRevisionConflict = hasRevisionConflict,
            ValidationErrors = validationErrors?.ToArray() ?? [],
            Error = error,
        };

    private static ShellConfigurationSaveResult CreateSaveResult(
        ShellConfigurationSaveStatus status,
        ShellConfigurationState state,
        DockConfigurationSaveStatus? storeStatus,
        DockConfigurationStoreError? error,
        IReadOnlyList<DockConfigurationValidationError>? validationErrors = null,
        DockConfigurationLoadResult? reloadResult = null) =>
        new()
        {
            Status = status,
            Revision = state.Revision,
            StoreStatus = storeStatus,
            Error = error,
            ValidationErrors = validationErrors ?? [],
            ReloadStatus = reloadResult?.Status,
            ReloadRevision = reloadResult?.Revision,
            ReloadError = reloadResult?.Error,
            State = state,
        };

    private static ShellConfigurationSaveStatus MapStoreSaveStatus(
        DockConfigurationSaveStatus status) =>
        status switch
        {
            DockConfigurationSaveStatus.Saved => ShellConfigurationSaveStatus.Saved,
            DockConfigurationSaveStatus.RevisionConflict => ShellConfigurationSaveStatus.RevisionConflict,
            DockConfigurationSaveStatus.ValidationFailed => ShellConfigurationSaveStatus.ValidationFailed,
            DockConfigurationSaveStatus.UnsupportedSchemaVersion =>
                ShellConfigurationSaveStatus.UnsupportedSchemaVersion,
            DockConfigurationSaveStatus.UnsupportedEnvelopeVersion =>
                ShellConfigurationSaveStatus.UnsupportedEnvelopeVersion,
            DockConfigurationSaveStatus.Failed => ShellConfigurationSaveStatus.Failed,
            _ => ShellConfigurationSaveStatus.Failed,
        };

    private void SetState(ShellConfigurationState state) =>
        Volatile.Write(ref _state, state);

    private void LogState(string prefix)
    {
        var state = _state;
        var level = state.Status switch
        {
            ShellConfigurationStatus.Invalid
                or ShellConfigurationStatus.UnsupportedSchemaVersion
                or ShellConfigurationStatus.UnsupportedEnvelopeVersion
                or ShellConfigurationStatus.Failed => LogLevel.Error,
            ShellConfigurationStatus.RecoveredFromBackup => LogLevel.Warning,
            _ => LogLevel.Information,
        };

        Log(
            $"{prefix}：{state.Status}，Revision={state.Revision}，"
            + $"Recovered={state.IsRecoveredFromBackup}，Conflict={state.HasRevisionConflict}，"
            + $"Error={state.Error?.Code ?? "NONE"}。",
            level);

        if (state.HasRevisionConflict)
        {
            Log($"{prefix}：存在 RevisionConflict 记录，当前状态使用磁盘最新 Revision。", LogLevel.Warning);
        }
    }

    private void Log(string message, LogLevel level) =>
        _log?.Write(level, LogCategory, message);

    private void ThrowIfDisposed() =>
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

    private CancellationTokenSource CreateLinkedCancellation(CancellationToken cancellationToken) =>
        CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _lifetimeCancellation.Token);
}
