namespace LeonWinDock.Core.Apps;

/// <summary>
/// 结构化启动描述。参数保持为独立 token，不在 Core 中拼接命令行。
/// </summary>
public sealed record AppLaunchDescriptor
{
    /// <summary>启动方式。</summary>
    public required AppLaunchKind Kind { get; init; }

    /// <summary>启动目标；具体解释由启动方式决定，Core 不检查其存在性。</summary>
    public required string Target { get; init; }

    /// <summary>
    /// 结构化参数列表。默认空集合表示没有参数；顺序与元素边界必须保留。
    /// </summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>可选的启动工作目录；只在允许的启动方式中使用。</summary>
    public string? WorkingDirectory { get; init; }
}
