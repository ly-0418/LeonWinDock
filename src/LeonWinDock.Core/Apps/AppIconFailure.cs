namespace LeonWinDock.Core.Apps;

/// <summary>结构化图标失败，不用于表达取消。</summary>
public sealed record AppIconFailure
{
    /// <summary>稳定失败分类。</summary>
    public required AppIconFailureKind Kind { get; init; }

    /// <summary>面向诊断的消息；不得包含密钥或令牌。</summary>
    public required string Message { get; init; }

    /// <summary>是否可能在源或环境变化后恢复。</summary>
    public bool IsTransient { get; init; }
}
