namespace LeonWinDock.Dock;

/// <summary>DIP 坐标系下的矩形。</summary>
public readonly record struct DockRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;

    public float Bottom => Y + Height;

    public float CenterX => X + (Width / 2f);

    public float CenterY => Y + (Height / 2f);
}

/// <summary>Dock 布局参数，单位均为 DIP。</summary>
public sealed record DockLayoutOptions
{
    /// <summary>图标边长；空间不足时会按可用宽度等比收缩。</summary>
    public float ItemSize { get; init; } = 48f;

    /// <summary>相邻图标的间距。</summary>
    public float ItemSpacing { get; init; } = 16f;

    /// <summary>面板左右两侧至少保留的内边距，整行图标在其间居中。</summary>
    public float HorizontalPadding { get; init; } = 20f;

    /// <summary>图标底边到面板底边的距离。</summary>
    public float BottomInset { get; init; } = 12f;

    /// <summary>图标行上方仍参与悬停命中的额外高度。</summary>
    public float HoverHeadroom { get; init; } = 12f;

    /// <summary>悬停时的缩放系数。</summary>
    public float HoverScale { get; init; } = 1.3f;

    /// <summary>按下时的缩放系数，相对于悬停状态再乘一次。</summary>
    public float PressScale { get; init; } = 0.9f;

    /// <summary>默认布局参数。</summary>
    public static DockLayoutOptions Default { get; } = new();

    internal void Validate()
    {
        if (ItemSize <= 0f)
        {
            throw new ArgumentException("图标边长必须为正数。", nameof(ItemSize));
        }

        if (ItemSpacing < 0f)
        {
            throw new ArgumentException("图标间距不能为负数。", nameof(ItemSpacing));
        }

        if (HorizontalPadding < 0f)
        {
            throw new ArgumentException("水平内边距不能为负数。", nameof(HorizontalPadding));
        }

        if (BottomInset < 0f)
        {
            throw new ArgumentException("底部内边距不能为负数。", nameof(BottomInset));
        }

        if (HoverHeadroom < 0f)
        {
            throw new ArgumentException("悬停余量不能为负数。", nameof(HoverHeadroom));
        }

        if (HoverScale <= 0f)
        {
            throw new ArgumentException("悬停缩放系数必须为正数。", nameof(HoverScale));
        }

        if (PressScale <= 0f)
        {
            throw new ArgumentException("按下缩放系数必须为正数。", nameof(PressScale));
        }
    }
}

/// <summary>
/// 一次布局计算的结果：每个项目的位置、尺寸以及可命中的行区域。
/// 纯逻辑、无副作用，所有坐标均为面板内的 DIP。
/// </summary>
public sealed class DockLayout
{
    private readonly DockRect[] _items;

    private DockLayout(
        int itemCount,
        float itemSize,
        float itemSpacing,
        float startX,
        float itemTop,
        float rowLeft,
        float rowRight,
        float rowTop,
        float panelWidth,
        float panelHeight,
        DockRect[] items)
    {
        ItemCount = itemCount;
        ItemSize = itemSize;
        ItemSpacing = itemSpacing;
        StartX = startX;
        ItemTop = itemTop;
        RowLeft = rowLeft;
        RowRight = rowRight;
        RowTop = rowTop;
        PanelWidth = panelWidth;
        PanelHeight = panelHeight;
        _items = items;
    }

    /// <summary>项目数量。</summary>
    public int ItemCount { get; }

    /// <summary>布局后实际使用的图标边长。</summary>
    public float ItemSize { get; }

    /// <summary>图标间距。</summary>
    public float ItemSpacing { get; }

    /// <summary>第一个项目的左边界。</summary>
    public float StartX { get; }

    /// <summary>图标行的上边界，不含悬停余量。</summary>
    public float ItemTop { get; }

    /// <summary>可命中区域的最左边界。</summary>
    public float RowLeft { get; }

    /// <summary>可命中区域的最右边界（不含）。</summary>
    public float RowRight { get; }

    /// <summary>可命中区域的最上边界。</summary>
    public float RowTop { get; }

    /// <summary>面板宽度。</summary>
    public float PanelWidth { get; }

    /// <summary>面板高度。</summary>
    public float PanelHeight { get; }

    /// <summary>每个项目的矩形，顺序与项目列表一致。</summary>
    public IReadOnlyList<DockRect> Items => _items;

    /// <summary>返回指定项目的矩形（未缩放时的位置与尺寸）。</summary>
    public DockRect ItemBounds(int index)
    {
        if ((uint)index >= (uint)_items.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return _items[index];
    }

    /// <summary>
    /// 在给定面板尺寸内排布项目：整行水平居中、图标底边对齐到面板底部内边距。
    /// 可用宽度不足时按比例收缩图标；收缩到 0 仍放不下则抛出异常。
    /// </summary>
    public static DockLayout Arrange(DockLayoutOptions options, int itemCount, float panelWidth, float panelHeight)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (itemCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(itemCount), "Dock 项目数量不能为负数。");
        }

        if (panelWidth <= 0f || panelHeight <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(panelWidth), "面板宽高必须为正数。");
        }

        if (itemCount == 0)
        {
            return new DockLayout(0, options.ItemSize, options.ItemSpacing, panelWidth / 2f, panelHeight, panelWidth / 2f, panelWidth / 2f, panelHeight, panelWidth, panelHeight, []);
        }

        var innerWidth = panelWidth - (2f * options.HorizontalPadding);
        var innerHeight = panelHeight - options.BottomInset;
        var spacing = options.ItemSpacing;

        var naturalWidth = (itemCount * options.ItemSize) + ((itemCount - 1) * spacing);
        var itemSize = naturalWidth > innerWidth
            ? (innerWidth - ((itemCount - 1) * spacing)) / itemCount
            : options.ItemSize;
        itemSize = MathF.Min(itemSize, innerHeight);
        if (itemSize <= 0f)
        {
            throw new ArgumentException(
                $"面板尺寸 {panelWidth:0.##}×{panelHeight:0.##} DIP 不足以容纳 {itemCount} 个 Dock 项目。", nameof(panelWidth));
        }

        var contentWidth = (itemCount * itemSize) + ((itemCount - 1) * spacing);
        var startX = (panelWidth - contentWidth) / 2f;
        var itemTop = panelHeight - options.BottomInset - itemSize;

        var items = new DockRect[itemCount];
        for (var index = 0; index < itemCount; index++)
        {
            items[index] = new DockRect(startX + (index * (itemSize + spacing)), itemTop, itemSize, itemSize);
        }

        var rowLeft = MathF.Max(0f, startX - (spacing / 2f));
        var rowRight = MathF.Min(panelWidth, startX + contentWidth + (spacing / 2f));
        var rowTop = MathF.Max(0f, itemTop - options.HoverHeadroom);

        return new DockLayout(itemCount, itemSize, spacing, startX, itemTop, rowLeft, rowRight, rowTop, panelWidth, panelHeight, items);
    }

    /// <summary>返回点所在的项目下标；点不在可命中区域内时返回 -1。</summary>
    /// <remarks>
    /// 每个项目的命中格从自身左边界外扩半个间距到右边界外扩半个间距，相邻格子无缝衔接，
    /// 因此落在图标间隙的点归属更近的那个项目，横向滑动时悬停不会在间隙处闪烁。
    /// </remarks>
    public int HitTest(float x, float y)
    {
        if (ItemCount == 0 || x < RowLeft || x >= RowRight || y < RowTop || y >= PanelHeight)
        {
            return -1;
        }

        var cellWidth = ItemSize + ItemSpacing;
        var index = (int)MathF.Floor((x - StartX + (ItemSpacing / 2f)) / cellWidth);
        return Math.Clamp(index, 0, ItemCount - 1);
    }
}
