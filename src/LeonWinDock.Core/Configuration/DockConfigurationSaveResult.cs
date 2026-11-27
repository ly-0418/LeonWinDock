using LeonWinDock.Core.Apps;

namespace LeonWinDock.Core.Configuration;

/// <summary>配置保存状态。</summary>
public enum DockConfigurationSaveStatus
{
    /// <summary>保存成功，Revision 已严格递增。</summary>
    Saved,

    /// <summary>调用方提供的 expectedRevision 与磁盘当前 Revision 不一致。</summary>
    RevisionConflict,

    /// <summary>配置未通过 Stage 3.4.2 的结构验证。</summary>
    ValidationFailed,

    /// <summary>配置 SchemaVersion 不受支持。</summary>
    UnsupportedSchemaVersion,

    /// <summary>现有存储信封 EnvelopeVersion 不受支持。</summary>
    UnsupportedEnvelopeVersion,

    /// <summary>文件访问、恢复或其他存储错误。</summary>
    Failed,
}

/// <summary>
/// 配置保存结果。普通业务失败通过状态表达；取消操作仍使用 <see cref="OperationCanceledException"/>。
/// </summary>
public sealed record DockConfigurationSaveResult
{
    private static readonly IReadOnlyList<DockConfigurationValidationError> NoValidationErrors = [];

    private DockConfigurationSaveResult(
        DockConfigurationSaveStatus status,
        long revision,
        IReadOnlyList<DockConfigurationValidationError>? validationErrors,
        DockConfigurationStoreError? error)
    {
        Status = status;
        Revision = revision;
        ValidationErrors = validationErrors is { Count: > 0 }
            ? validationErrors.ToArray()
            : NoValidationErrors;
        Error = error;
    }

    public DockConfigurationSaveStatus Status { get; }

    /// <summary>成功保存后的新 Revision；冲突时为磁盘当前 Revision；其他失败为 0。</summary>
    public long Revision { get; }

    public IReadOnlyList<DockConfigurationValidationError> ValidationErrors { get; }

    public DockConfigurationStoreError? Error { get; }

    public bool IsSuccess => Status == DockConfigurationSaveStatus.Saved;

    public static DockConfigurationSaveResult Saved(long revision)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(revision);
        return new(DockConfigurationSaveStatus.Saved, revision, null, null);
    }

    public static DockConfigurationSaveResult RevisionConflict(long currentRevision)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(currentRevision);
        return new(
            DockConfigurationSaveStatus.RevisionConflict,
            currentRevision,
            null,
            new DockConfigurationStoreError(
                DockConfigurationStoreErrorCodes.RevisionConflict,
                $"expectedRevision 与磁盘当前 Revision（{currentRevision}）不一致。"));
    }

    public static DockConfigurationSaveResult ValidationFailed(
        IReadOnlyList<DockConfigurationValidationError> validationErrors)
    {
        ArgumentNullException.ThrowIfNull(validationErrors);
        if (validationErrors.Count == 0)
        {
            throw new ArgumentException("验证失败结果必须包含至少一个验证错误。", nameof(validationErrors));
        }

        return new(DockConfigurationSaveStatus.ValidationFailed, 0, validationErrors, null);
    }

    public static DockConfigurationSaveResult UnsupportedSchemaVersion(
        DockConfigurationStoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(DockConfigurationSaveStatus.UnsupportedSchemaVersion, 0, null, error);
    }

    public static DockConfigurationSaveResult UnsupportedEnvelopeVersion(
        DockConfigurationStoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(DockConfigurationSaveStatus.UnsupportedEnvelopeVersion, 0, null, error);
    }

    public static DockConfigurationSaveResult Failed(DockConfigurationStoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(DockConfigurationSaveStatus.Failed, 0, null, error);
    }
}
