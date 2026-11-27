namespace LeonWinDock.Shell.Configuration;

/// <summary>Shell 配置生命周期自身的稳定诊断代码。</summary>
internal static class ShellConfigurationErrorCodes
{
    internal const string NotInitialized = "SHELL_CONFIG_NOT_INITIALIZED";
    internal const string InitialSaveValidationFailed = "SHELL_CONFIG_INITIAL_SAVE_VALIDATION_FAILED";
    internal const string InitialSaveConflictReloadNotFound =
        "SHELL_CONFIG_INITIAL_CONFLICT_RELOAD_NOT_FOUND";
    internal const string InitialSaveFailed = "SHELL_CONFIG_INITIAL_SAVE_FAILED";
    internal const string UnexpectedLoadStatus = "SHELL_CONFIG_UNEXPECTED_LOAD_STATUS";
    internal const string UnexpectedSaveStatus = "SHELL_CONFIG_UNEXPECTED_SAVE_STATUS";
}
