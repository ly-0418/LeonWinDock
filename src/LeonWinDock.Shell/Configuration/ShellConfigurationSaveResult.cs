using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;

namespace LeonWinDock.Shell.Configuration;

/// <summary>Shell 统一保存入口的结果状态。</summary>
internal enum ShellConfigurationSaveStatus
{
    Saved,
    NotInitialized,
    RevisionConflict,
    ValidationFailed,
    UnsupportedSchemaVersion,
    UnsupportedEnvelopeVersion,
    Failed,
}

/// <summary>
/// 统一保存入口结果。冲突时保留 Store 的冲突信息，并附加冲突后重新加载的结果状态。
/// </summary>
internal sealed record ShellConfigurationSaveResult
{
    private static readonly IReadOnlyList<DockConfigurationValidationError> NoValidationErrors = [];

    public ShellConfigurationSaveStatus Status { get; init; }

    /// <summary>操作结束后的 Shell 当前 Revision；未初始化或失败时保持原值。</summary>
    public long Revision { get; init; }

    /// <summary>Store 保存状态；本地 baseRevision 检查失败时为 null。</summary>
    public DockConfigurationSaveStatus? StoreStatus { get; init; }

    public DockConfigurationStoreError? Error { get; init; }

    public IReadOnlyList<DockConfigurationValidationError> ValidationErrors { get; init; } =
        NoValidationErrors;

    /// <summary>RevisionConflict 后重新加载的状态；其他情况为 null。</summary>
    public DockConfigurationLoadStatus? ReloadStatus { get; init; }

    public long? ReloadRevision { get; init; }

    public DockConfigurationStoreError? ReloadError { get; init; }

    public ShellConfigurationState State { get; init; } = ShellConfigurationState.NotInitialized;

    public bool IsSuccess => Status == ShellConfigurationSaveStatus.Saved;

    internal ShellConfigurationSaveResult WithPublicCopies() =>
        this with
        {
            ValidationErrors = ValidationErrors.ToArray(),
            State = State.WithPublicCopies(),
        };
}
