namespace LeonWinDock.Core.Apps;

/// <summary>
/// 图标来源描述，不包含像素、Surface、缓存键或加载状态。
/// </summary>
public sealed record AppIconDescriptor
{
    /// <summary>图标来源类型；默认自动推导。</summary>
    public AppIconSourceKind Kind { get; init; } = AppIconSourceKind.Automatic;

    /// <summary>来源引用；Automatic 时必须为 null，其他来源必须非空白。</summary>
    public string? Reference { get; init; }
}
