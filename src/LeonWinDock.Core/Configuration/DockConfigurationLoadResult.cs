using LeonWinDock.Core.Apps;

namespace LeonWinDock.Core.Configuration;

/// <summary>配置加载状态。</summary>
public enum DockConfigurationLoadStatus
{
    /// <summary>主配置正常加载。</summary>
    Loaded,

    /// <summary>首次使用，没有主配置或可用备份。</summary>
    NotFound,

    /// <summary>主配置不可用，已从备份恢复。</summary>
    RecoveredFromBackup,

    /// <summary>文件内容损坏或未通过结构验证。</summary>
    Invalid,

    /// <summary>配置 SchemaVersion 不受支持。</summary>
    UnsupportedSchemaVersion,

    /// <summary>存储信封 EnvelopeVersion 不受支持。</summary>
    UnsupportedEnvelopeVersion,

    /// <summary>文件访问或其他系统错误。</summary>
    Failed,
}

/// <summary>
/// 配置加载结果。失败时 <see cref="Configuration"/> 必须为 null，不能把无效配置交给调用方。
/// </summary>
public sealed record DockConfigurationLoadResult
{
    private static readonly IReadOnlyList<DockConfigurationValidationError> NoValidationErrors = [];

    private DockConfigurationLoadResult(
        DockConfigurationLoadStatus status,
        DockConfiguration? configuration,
        long revision,
        IReadOnlyList<DockConfigurationValidationError>? validationErrors,
        DockConfigurationStoreError? error)
    {
        Status = status;
        Configuration = configuration;
        Revision = revision;
        ValidationErrors = validationErrors is { Count: > 0 }
            ? validationErrors.ToArray()
            : NoValidationErrors;
        Error = error;
    }

    public DockConfigurationLoadStatus Status { get; }

    /// <summary>仅在 <see cref="DockConfigurationLoadStatus.Loaded"/> 或 <see cref="DockConfigurationLoadStatus.RecoveredFromBackup"/> 时非 null。</summary>
    public DockConfiguration? Configuration { get; }

    /// <summary>成功加载时的存储 Revision；失败时为 0 或冲突当前值。</summary>
    public long Revision { get; }

    public IReadOnlyList<DockConfigurationValidationError> ValidationErrors { get; }

    public DockConfigurationStoreError? Error { get; }

    public bool IsSuccess =>
        Status is DockConfigurationLoadStatus.Loaded or DockConfigurationLoadStatus.RecoveredFromBackup;

    public static DockConfigurationLoadResult Loaded(DockConfiguration configuration, long revision)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentOutOfRangeException.ThrowIfNegative(revision);
        return new(DockConfigurationLoadStatus.Loaded, configuration, revision, null, null);
    }

    public static DockConfigurationLoadResult NotFound() =>
        new(DockConfigurationLoadStatus.NotFound, null, 0, null, null);

    public static DockConfigurationLoadResult RecoveredFromBackup(
        DockConfiguration configuration,
        long revision)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentOutOfRangeException.ThrowIfNegative(revision);
        return new(DockConfigurationLoadStatus.RecoveredFromBackup, configuration, revision, null, null);
    }

    public static DockConfigurationLoadResult Invalid(
        IReadOnlyList<DockConfigurationValidationError> validationErrors,
        DockConfigurationStoreError error)
    {
        ArgumentNullException.ThrowIfNull(validationErrors);
        ArgumentNullException.ThrowIfNull(error);
        return new(DockConfigurationLoadStatus.Invalid, null, 0, validationErrors, error);
    }

    public static DockConfigurationLoadResult UnsupportedSchemaVersion(
        DockConfigurationStoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(DockConfigurationLoadStatus.UnsupportedSchemaVersion, null, 0, null, error);
    }

    public static DockConfigurationLoadResult UnsupportedEnvelopeVersion(
        DockConfigurationStoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(DockConfigurationLoadStatus.UnsupportedEnvelopeVersion, null, 0, null, error);
    }

    public static DockConfigurationLoadResult Failed(DockConfigurationStoreError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(DockConfigurationLoadStatus.Failed, null, 0, null, error);
    }
}
