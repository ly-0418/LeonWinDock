namespace LeonWinDock.Core.Apps;

/// <summary>
/// 持久化应用定义。不包含固定状态、排序、运行状态或任何平台/UI 对象。
/// </summary>
public sealed record AppItem
{
    /// <summary>稳定业务身份。</summary>
    public required AppItemId Id { get; init; }

    /// <summary>用户可见名称；验证器只检查空白，不修改原值。</summary>
    public required string DisplayName { get; init; }

    /// <summary>应用对象类型。</summary>
    public required AppItemKind Kind { get; init; }

    /// <summary>结构化启动描述。</summary>
    public required AppLaunchDescriptor Launch { get; init; }

    /// <summary>图标来源描述；运行时为 null 会被验证器拒绝。</summary>
    public AppIconDescriptor Icon { get; init; } = new();

    /// <summary>是否由 LeonWinDock 作为系统预设创建；不影响验证规则。</summary>
    public bool IsSystemPreset { get; init; }
}
