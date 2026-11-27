namespace LeonWinDock.Core.Apps;

/// <summary>
/// 一个固定的 Dock 成员关系。位于 Entries 中即表示已固定，列表顺序即 Dock 顺序。
/// </summary>
public sealed record DockEntry
{
    /// <summary>被固定的应用身份。</summary>
    public required AppItemId AppId { get; init; }
}
