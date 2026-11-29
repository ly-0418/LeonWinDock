namespace LeonWinDock.Core.Apps;

/// <summary>
/// 一次启动失败的结构化诊断。Message 面向日志/诊断，不应包含参数 token 原文或完整敏感路径。
/// <see cref="IsTransient"/> 仅作提示，不代表实现会重试。
/// </summary>
public sealed record AppLaunchFailure
{
    /// <summary>稳定失败分类。</summary>
    public required AppLaunchFailureKind Kind { get; init; }

    /// <summary>脱敏后的失败说明。</summary>
    public required string Message { get; init; }

    /// <summary>是否可能由瞬时条件引起；仅 informational，不触发重试。</summary>
    public bool IsTransient { get; init; }
}
