using LeonWinDock.Platform.Windows.Composition;

namespace LeonWinDock.Dock;

/// <summary>缩放动画时长。全部由合成器驱动，时长只影响动画节奏，不占用 UI 线程。</summary>
public sealed record DockAnimationTiming
{
    /// <summary>鼠标进入图标：放大到悬停尺寸。</summary>
    public TimeSpan HoverEnter { get; init; } = TimeSpan.FromMilliseconds(220);

    /// <summary>鼠标离开图标：恢复原始尺寸。</summary>
    public TimeSpan HoverLeave { get; init; } = TimeSpan.FromMilliseconds(180);

    /// <summary>按下：在悬停尺寸基础上缩小。</summary>
    public TimeSpan Press { get; init; } = TimeSpan.FromMilliseconds(90);

    /// <summary>抬起：回到悬停尺寸。</summary>
    public TimeSpan Release { get; init; } = TimeSpan.FromMilliseconds(160);

    /// <summary>Jelly 作用场跟随指针移动时的平滑时长。</summary>
    public TimeSpan JellyTracking { get; init; } = TimeSpan.FromMilliseconds(170);

    /// <summary>指针离开或捕获丢失后，整场 Jelly 形变恢复基础状态的时长。</summary>
    public TimeSpan JellyReturn { get; init; } = TimeSpan.FromMilliseconds(220);

    /// <summary>默认动画时长。</summary>
    public static DockAnimationTiming Default { get; } = new();

    internal void Validate()
    {
        if (HoverEnter <= TimeSpan.Zero || HoverLeave <= TimeSpan.Zero || Press <= TimeSpan.Zero || Release <= TimeSpan.Zero
            || JellyTracking <= TimeSpan.Zero || JellyReturn <= TimeSpan.Zero)
        {
            throw new ArgumentException("动画时长必须为正数。", nameof(HoverEnter));
        }
    }
}

/// <summary>Dock 面板的颜色定义。</summary>
public sealed record DockTheme
{
    // 静态字段必须声明在 Default 之前：静态初始化按文本顺序执行，
    // Default 实例的字段初始化器要读取这个数组。
    internal static readonly RgbaColor[] DefaultItemColors =
    [
        new(255, 95, 86),
        new(255, 149, 0),
        new(52, 199, 89),
        new(40, 175, 200),
        new(10, 132, 255),
        new(94, 92, 230),
        new(175, 82, 222),
        new(255, 55, 95),
    ];

    /// <summary>面板底色：浅色、半透明。</summary>
    public RgbaColor PanelColor { get; init; } = new(246, 246, 248, 184);

    /// <summary>占位图标中央符号的颜色。</summary>
    public RgbaColor GlyphColor { get; init; } = new(255, 255, 255, 235);

    /// <summary>占位图标底板颜色，按项目下标循环使用。</summary>
    public IReadOnlyList<RgbaColor> ItemColors { get; init; } = DefaultItemColors;

    /// <summary>默认主题。</summary>
    public static DockTheme Default { get; } = new();

    internal RgbaColor ItemColorAt(int index)
    {
        var count = ItemColors.Count;
        return ItemColors[((index % count) + count) % count];
    }
}

/// <summary>Dock 模块的配置。本阶段由代码构造，尚未接入设置存储。</summary>
public sealed record DockOptions
{
    /// <summary>
    /// 显式覆盖条体宽度，DIP；0 表示按项目数量、图标、间距和左右内边距推导。
    /// 仅用于测试与极端尺寸防线，生产路径使用 0。
    /// </summary>
    public float PanelWidthDip { get; init; }

    /// <summary>
    /// 显式覆盖窗口客户区高度，DIP；0 表示按 hover 视觉峰值、底部内边距和顶部缓冲推导。
    /// 仅用于测试与极端尺寸防线，生产路径使用 0。
    /// </summary>
    public float PanelHeightDip { get; init; }

    /// <summary>面板圆角半径，DIP。</summary>
    public float PanelCornerRadiusDip { get; init; } = 26f;

    /// <summary>面板底边与工作区底边的间距，DIP。</summary>
    public float BottomMarginDip { get; init; } = 12f;

    /// <summary>窗口标题，仅用于诊断工具与任务列表识别。</summary>
    public string WindowTitle { get; init; } = "LeonWinDock.Dock";

    /// <summary>是否置顶。默认置顶，Dock 作为桌面工具需要保持在普通窗口之上。</summary>
    public bool TopMost { get; init; } = true;

    /// <summary>Dock 项目列表。</summary>
    public IReadOnlyList<DockItem> Items { get; init; } = DockItemCatalog.CreatePlaceholders();

    /// <summary>布局参数。</summary>
    public DockLayoutOptions Layout { get; init; } = DockLayoutOptions.Default;

    /// <summary>颜色定义。</summary>
    public DockTheme Theme { get; init; } = DockTheme.Default;

    /// <summary>动画时长。</summary>
    public DockAnimationTiming Animation { get; init; } = DockAnimationTiming.Default;

    /// <summary>默认配置。</summary>
    public static DockOptions Default { get; } = new();

    internal void Validate()
    {
        if (PanelWidthDip < 0f || PanelHeightDip < 0f)
        {
            throw new ArgumentException("面板宽高覆盖值不能为负数；0 表示自动推导。", nameof(PanelWidthDip));
        }

        if (PanelCornerRadiusDip < 0f)
        {
            throw new ArgumentException("面板圆角半径不能为负数。", nameof(PanelCornerRadiusDip));
        }

        if (BottomMarginDip < 0f)
        {
            throw new ArgumentException("底部间距不能为负数。", nameof(BottomMarginDip));
        }

        if (string.IsNullOrWhiteSpace(WindowTitle))
        {
            throw new ArgumentException("窗口标题不能为空。", nameof(WindowTitle));
        }

        ArgumentNullException.ThrowIfNull(Items);
        ArgumentNullException.ThrowIfNull(Layout);
        ArgumentNullException.ThrowIfNull(Theme);
        ArgumentNullException.ThrowIfNull(Animation);
        ArgumentNullException.ThrowIfNull(Theme.ItemColors);

        if (Theme.ItemColors.Count == 0)
        {
            throw new ArgumentException("图标底板颜色列表不能为空。", nameof(Theme));
        }

        Layout.Validate();
        Animation.Validate();

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in Items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Id))
            {
                throw new ArgumentException("Dock 项目必须包含非空的 Id。", nameof(Items));
            }

            if (!seen.Add(item.Id))
            {
                throw new ArgumentException($"Dock 项目 Id 重复：{item.Id}", nameof(Items));
            }
        }
    }
}
