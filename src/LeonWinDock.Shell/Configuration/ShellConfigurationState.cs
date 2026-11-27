using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;

namespace LeonWinDock.Shell.Configuration;

/// <summary>
/// Shell 配置当前状态。Revision 是存储内容修订号，不是 SchemaVersion、LayoutGeneration 或 IconGeneration。
/// </summary>
internal enum ShellConfigurationStatus
{
    NotInitialized,
    Loaded,
    DefaultCreated,
    RecoveredFromBackup,
    Invalid,
    UnsupportedSchemaVersion,
    UnsupportedEnvelopeVersion,
    Failed,
}

/// <summary>
/// 协调器持有的只读配置状态快照。对外返回时会对配置和验证错误集合再做一次防御性复制。
/// </summary>
internal sealed record ShellConfigurationState
{
    private static readonly IReadOnlyList<DockConfigurationValidationError> NoValidationErrors = [];

    public ShellConfigurationStatus Status { get; init; }

    public DockConfiguration? Configuration { get; init; }

    public long Revision { get; init; }

    public DockConfigurationLoadStatus? LastLoadStatus { get; init; }

    public DockConfigurationSaveStatus? LastSaveStatus { get; init; }

    public bool HasRevisionConflict { get; init; }

    public IReadOnlyList<DockConfigurationValidationError> ValidationErrors { get; init; } =
        NoValidationErrors;

    public DockConfigurationStoreError? Error { get; init; }

    public bool IsInitialized =>
        (Status is ShellConfigurationStatus.Loaded
            or ShellConfigurationStatus.DefaultCreated
            or ShellConfigurationStatus.RecoveredFromBackup)
        && Configuration is not null;

    public bool IsRecoveredFromBackup =>
        Status == ShellConfigurationStatus.RecoveredFromBackup
        || LastLoadStatus == DockConfigurationLoadStatus.RecoveredFromBackup;

    internal static ShellConfigurationState NotInitialized { get; } =
        new() { Status = ShellConfigurationStatus.NotInitialized };

    internal ShellConfigurationState WithPublicCopies() =>
        this with
        {
            Configuration = DockConfigurationSnapshot.Clone(Configuration),
            ValidationErrors = ValidationErrors.ToArray(),
        };
}
