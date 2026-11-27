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
    public float ItemSpacing { get; init; } = 6f;

    /// <summary>条体左右两侧的内边距，整行图标在其间居中。</summary>
    public float HorizontalPadding { get; init; } = 14f;

    /// <summary>条体上边到图标顶边的距离；与 <see cref="BottomInset"/> 相等时图标在条体内垂直居中。</summary>
    public float TopInset { get; init; } = 5f;

    /// <summary>图标底边到条体底边的距离。</summary>
    public float BottomInset { get; init; } = 5f;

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

        if (TopInset < 0f)
        {
            throw new ArgumentException("顶部内边距不能为负数。", nameof(TopInset));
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
/// 纯逻辑、无副作用；项目坐标是窗口客户区内的 DIP，条体背景通过 <see cref="PanelTop"/> 偏移。
/// </summary>
public sealed class DockLayout
{
    private const float HoverWindowBufferDip = 3f;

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
        float panelTop,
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
        PanelTop = panelTop;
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

    /// <summary>条体背景宽度，DIP。</summary>
    public float PanelWidth { get; }

    /// <summary>条体背景可见高度，DIP。</summary>
    public float PanelHeight { get; }

    /// <summary>条体背景顶部在窗口客户区内的偏移，DIP；其上为透明悬停余量。</summary>
    public float PanelTop { get; }

    /// <summary>条体背景底边的窗口坐标，DIP。</summary>
    public float PanelBottom => PanelTop + PanelHeight;

    /// <summary>窗口客户区宽度，DIP；当前与条体宽度一致。</summary>
    public float WindowWidth => PanelWidth;

    /// <summary>窗口客户区高度，DIP；包含条体上方的透明悬停余量。</summary>
    public float WindowHeight => PanelTop + PanelHeight;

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
    /// 按 Windows 窗口几何创建 Dock 布局：条体尺寸由图标、间距、内边距推导，
    /// 窗口额外保留条体上方的透明余量，供 hover 放大时图标向上冒出。
    /// 传入了正数覆盖值时，仍以显式窗口尺寸为准，供测试与极端尺寸防线使用。
    /// </summary>
    public static DockLayout ArrangeDockBar(
        DockLayoutOptions options,
        int itemCount,
        float panelWidthOverride = 0f,
        float windowHeightOverride = 0f)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (itemCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(itemCount), "Dock 项目数量不能为负数。");
        }

        var horizontalPadding = options.HorizontalPadding;
        var naturalWidth = (itemCount * options.ItemSize) + (MathF.Max(0, itemCount - 1) * options.ItemSpacing);
        var derivedPanelWidth = MathF.Max(1f, naturalWidth + (2f * horizontalPadding));
        var panelWidth = panelWidthOverride > 0f ? panelWidthOverride : derivedPanelWidth;
        var panelHeight = options.TopInset + options.ItemSize + options.BottomInset;

        // 实际 Jelly 的 Y 峰值是 CenterScaleY=1.35；HoverScale=1.3 只是图标目标桶口径。
        // 窗口高度必须覆盖真实视觉峰值，否则 hover 会在窗口顶部被裁掉。
        var hoverPeakScale = MathF.Max(options.HoverScale, DockJellyParameters.Default.CenterScaleY);
        var hoverPeak = options.ItemSize * hoverPeakScale;
        var derivedWindowHeight = options.BottomInset + hoverPeak + HoverWindowBufferDip;
        var windowHeight = windowHeightOverride > 0f
            ? MathF.Max(panelHeight, windowHeightOverride)
            : MathF.Max(panelHeight, derivedWindowHeight);
        var panelTop = MathF.Max(0f, windowHeight - panelHeight);

        return Arrange(options, itemCount, panelWidth, panelHeight, panelTop);
    }

    /// <summary>
    /// 在给定条体尺寸内排布项目：整行水平居中、图标底边对齐到条体底部内边距。
    /// 可用宽度不足时按比例收缩图标；收缩到 0 仍放不下则抛出异常。
    /// <paramref name="panelTop"/> 是条体背景相对窗口客户区顶部的偏移。
    /// </summary>
    public static DockLayout Arrange(DockLayoutOptions options, int itemCount, float panelWidth, float panelHeight)
        => Arrange(options, itemCount, panelWidth, panelHeight, 0f);

    public static DockLayout Arrange(
        DockLayoutOptions options,
        int itemCount,
        float panelWidth,
        float panelHeight,
        float panelTop)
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

        if (panelTop < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(panelTop), "条体顶部偏移不能为负数。");
        }

        if (itemCount == 0)
        {
            return new DockLayout(
                0,
                options.ItemSize,
                options.ItemSpacing,
                panelWidth / 2f,
                panelTop + panelHeight,
                panelWidth / 2f,
                panelWidth / 2f,
                panelTop,
                panelWidth,
                panelHeight,
                panelTop,
                []);
        }

        var innerWidth = panelWidth - (2f * options.HorizontalPadding);
        var innerHeight = panelHeight - options.TopInset - options.BottomInset;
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
        var itemTop = panelTop + panelHeight - options.BottomInset - itemSize;

        var items = new DockRect[itemCount];
        for (var index = 0; index < itemCount; index++)
        {
            items[index] = new DockRect(startX + (index * (itemSize + spacing)), itemTop, itemSize, itemSize);
        }

        var rowLeft = MathF.Max(0f, startX - (spacing / 2f));
        var rowRight = MathF.Min(panelWidth, startX + contentWidth + (spacing / 2f));
        // 悬停余量只能落在可见条体内；窗口上方的透明头部不参与命中。
        var rowTop = MathF.Max(panelTop, itemTop - options.HoverHeadroom);

        return new DockLayout(
            itemCount,
            itemSize,
            spacing,
            startX,
            itemTop,
            rowLeft,
            rowRight,
            rowTop,
            panelWidth,
            panelHeight,
            panelTop,
            items);
    }

    /// <summary>返回点所在的项目下标；点不在可命中区域内时返回 -1。</summary>
    /// <remarks>
    /// 每个项目的命中格从自身左边界外扩半个间距到右边界外扩半个间距，相邻格子无缝衔接，
    /// 因此落在图标间隙的点归属更近的那个项目，横向滑动时悬停不会在间隙处闪烁。
    /// </remarks>
    public int HitTest(float x, float y)
    {
        if (ItemCount == 0 || x < RowLeft || x >= RowRight || y < RowTop || y >= PanelBottom)
        {
            return -1;
        }

        var cellWidth = ItemSize + ItemSpacing;
        var index = (int)MathF.Floor((x - StartX + (ItemSpacing / 2f)) / cellWidth);
        return Math.Clamp(index, 0, ItemCount - 1);
    }

    /// <summary>
    /// 按当前 Jelly 目标的可见矩形做命中。条体上方（headroom）只接受真实落入可见矩形的项；
    /// 条体内部先按可见矩形选择，未被任何放大矩形覆盖时回退到基础列命中。多个矩形重叠时
    /// 取中心距离更近者，并列保留较小下标，避免放大邻居在重叠区域抢走光标。
    /// </summary>
    public int HitTestVisible(float x, float y, ReadOnlySpan<DockJellyTarget> targets)
    {
        if (targets.Length != ItemCount || ItemCount == 0)
        {
            throw new ArgumentException("目标数组长度必须与项目数量一致。", nameof(targets));
        }

        if (x < 0f || x > WindowWidth || y < 0f || y > WindowHeight)
        {
            return -1;
        }

        var bestIndex = -1;
        var bestDistance = float.PositiveInfinity;
        for (var index = 0; index < ItemCount; index++)
        {
            var visible = GetVisibleBounds(index, targets[index]);
            if (x < visible.X || x >= visible.Right || y < visible.Y || y >= visible.Bottom)
            {
                continue;
            }

            var distance = MathF.Abs(x - visible.CenterX);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = index;
            }
        }

        if (bestIndex >= 0)
        {
            return bestIndex;
        }

        // 条体内部仍允许基础列命中，以保留内边距、图标间隙和底部留白的既有归属。
        return y >= RowTop && y < PanelBottom ? HitTest(x, y) : -1;
    }

    /// <summary>返回项目在当前 Jelly 目标下的可见矩形，坐标为窗口客户区 DIP。</summary>
    public DockRect GetVisibleBounds(int index, DockJellyTarget target)
    {
        if ((uint)index >= (uint)ItemCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        var bounds = _items[index];
        var halfWidth = ItemSize * target.ScaleX / 2f;
        var height = ItemSize * target.ScaleY;
        return new DockRect(
            bounds.CenterX + target.OffsetX - halfWidth,
            bounds.Bottom - height,
            halfWidth * 2f,
            height);
    }
}
