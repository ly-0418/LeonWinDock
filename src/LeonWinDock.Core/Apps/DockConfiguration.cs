namespace LeonWinDock.Core.Apps;

/// <summary>
/// Dock 的持久化配置。Entries 只保存固定项目，其顺序就是固定 Dock 顺序。
/// </summary>
public sealed record DockConfiguration
{
    /// <summary>当前支持的配置结构版本。</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>配置结构版本，不是内容修订号。</summary>
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>已知应用定义；可以包含尚未固定到 Dock 的定义。</summary>
    public IReadOnlyList<AppItem> Apps { get; init; } = [];

    /// <summary>固定 Dock 成员的有序列表；不包含临时运行项目。</summary>
    public IReadOnlyList<DockEntry> Entries { get; init; } = [];
}
