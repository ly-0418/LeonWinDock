namespace LeonWinDock.Core.Configuration;

/// <summary>
/// 存储层错误。与 <see cref="Apps.DockConfigurationValidationError"/> 分离，避免把文件/版本/并发错误伪装成业务验证错误。
/// </summary>
public sealed record DockConfigurationStoreError(string Code, string Message);

/// <summary>
/// 稳定的配置存储错误代码。
/// </summary>
public static class DockConfigurationStoreErrorCodes
{
    public const string NotFound = "CONFIG_STORE_NOT_FOUND";
    public const string InvalidJson = "CONFIG_STORE_INVALID_JSON";
    public const string InvalidData = "CONFIG_STORE_INVALID_DATA";
    public const string UnsupportedEnvelope = "CONFIG_STORE_UNSUPPORTED_ENVELOPE";
    public const string UnsupportedSchema = "CONFIG_STORE_UNSUPPORTED_SCHEMA";
    public const string RevisionConflict = "CONFIG_STORE_REVISION_CONFLICT";
    public const string RevisionInvalid = "CONFIG_STORE_REVISION_INVALID";
    public const string RevisionOverflow = "CONFIG_STORE_REVISION_OVERFLOW";
    public const string AccessDenied = "CONFIG_STORE_ACCESS_DENIED";
    public const string IoError = "CONFIG_STORE_IO_ERROR";
    public const string BackupUnavailable = "CONFIG_STORE_BACKUP_UNAVAILABLE";
    public const string BackupWriteFailed = "CONFIG_STORE_BACKUP_WRITE_FAILED";
    public const string RecoveryFailed = "CONFIG_STORE_RECOVERY_FAILED";
    public const string SerializationFailed = "CONFIG_STORE_SERIALIZATION_FAILED";
}
