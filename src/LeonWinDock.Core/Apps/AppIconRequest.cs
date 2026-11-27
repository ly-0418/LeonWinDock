namespace LeonWinDock.Core.Apps;

/// <summary>
/// 一次图标请求。只包含平台实现需要的最小字段，不包含主题、布局、
/// 显示名称、DPI 或任何 UI/Composition 对象。
/// </summary>
public sealed record AppIconRequest
{
    /// <summary>应用对象类型。</summary>
    public required AppItemKind ItemKind { get; init; }

    /// <summary>图标来源描述。</summary>
    public required AppIconDescriptor Icon { get; init; }

    /// <summary>启动目标；具体解释由平台实现决定。</summary>
    public required string LaunchTarget { get; init; }

    /// <summary>目标正方形画布边长，单位为像素；v1 上限为 256。</summary>
    public required int TargetPixelSize { get; init; }
}
