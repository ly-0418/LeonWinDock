namespace LeonWinDock.Dock;

/// <summary>Dock 项目数据来源。本阶段只提供占位项目，真实应用列表在后续阶段替换。</summary>
public static class DockItemCatalog
{
    /// <summary>默认占位项目数量。</summary>
    public const int PlaceholderCount = 8;

    /// <summary>创建指定数量的占位项目，标识稳定且互不重复。</summary>
    public static IReadOnlyList<DockItem> CreatePlaceholders(int count = PlaceholderCount)
    {
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "占位项目数量不能为负数。");
        }

        return Enumerable.Range(0, count).Select(DockItem.CreatePlaceholder).ToArray();
    }
}
