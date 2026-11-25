using LeonWinDock.Platform.Windows.Composition;

namespace LeonWinDock.Dock;

/// <summary>
/// Dock 的视觉树：面板、每个项目的容器与底板、底板中央的符号。
/// 只负责创建视觉节点和设置缩放目标，不处理鼠标，也不保存交互状态。
/// 所有成员只在窗口拥有线程上调用。
/// </summary>
internal sealed class DockVisualTree : IDisposable
{
    private const float GlyphSizeDip = 18f;
    private const float GlyphSquareRadiusDip = 5f;
    private const float PlateRadiusRatio = 0.28f;

    private readonly CompositionVisualNode _panel;
    private readonly CompositionVisualNode[] _itemNodes;
    private bool _disposed;

    private DockVisualTree(CompositionVisualNode panel, CompositionVisualNode[] itemNodes)
    {
        _panel = panel;
        _itemNodes = itemNodes;
    }

    /// <summary>面板节点。</summary>
    public CompositionVisualNode Panel => _panel;

    /// <summary>项目容器数量。</summary>
    public int ItemCount => _itemNodes.Length;

    /// <summary>
    /// 创建整棵视觉树并挂到合成宿主的根节点。
    /// 任一步失败都会释放已创建的节点，不留下游离的视觉对象。
    /// </summary>
    public static DockVisualTree Create(
        CompositionHost composition,
        DockLayout layout,
        DockTheme theme,
        float panelCornerRadiusDip)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(theme);

        var radius = Math.Clamp(panelCornerRadiusDip, 0f, MathF.Min(layout.PanelWidth, layout.PanelHeight) / 2f);
        var panel = composition.CreateRoundedRectangle(layout.PanelWidth, layout.PanelHeight, radius, theme.PanelColor);
        var itemNodes = new CompositionVisualNode[layout.ItemCount];
        var tree = new DockVisualTree(panel, itemNodes);

        try
        {
            composition.Root.AddChild(panel);

            for (var index = 0; index < layout.ItemCount; index++)
            {
                itemNodes[index] = CreateItem(composition, index, layout.ItemBounds(index), theme.ItemColorAt(index), theme.GlyphColor);
                panel.AddChild(itemNodes[index]);
            }

            return tree;
        }
        catch
        {
            tree.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 把某个项目动画过渡到目标缩放，目标为 1 即恢复原始尺寸。
    /// 缩放中心是项目底边中点：图标放大时向上生长，底边保持在面板内。
    /// </summary>
    public void SetItemScaleTarget(int index, float targetScale, TimeSpan duration)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (index < 0 || index >= _itemNodes.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        _itemNodes[index].StartScaleAnimation(targetScale, duration);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // 释放面板即级联释放全部项目节点；面板已挂在合成根节点上时，会先从根节点摘除。
        _panel.Dispose();
    }

    private static CompositionVisualNode CreateItem(
        CompositionHost composition,
        int index,
        DockRect bounds,
        RgbaColor plateColor,
        RgbaColor glyphColor)
    {
        var item = composition.CreateContainerVisual();
        item.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        item.SetCenterPoint(bounds.Width / 2f, bounds.Height);

        var plate = composition.CreateRoundedRectangle(
            bounds.Width,
            bounds.Height,
            bounds.Width * PlateRadiusRatio,
            plateColor);
        item.AddChild(plate);

        // 占位符号：圆形与圆角方形按项目交替，便于肉眼区分不同项目。
        var glyphSize = MathF.Min(GlyphSizeDip, bounds.Width * 0.375f);
        var glyphRatio = glyphSize / GlyphSizeDip;
        var glyphRadius = index % 2 == 0
            ? glyphSize / 2f
            : Math.Clamp(GlyphSquareRadiusDip * glyphRatio, 0f, glyphSize / 2f);

        var glyph = composition.CreateRoundedRectangle(glyphSize, glyphSize, glyphRadius, glyphColor);
        glyph.SetBounds((bounds.Width - glyphSize) / 2f, (bounds.Height - glyphSize) / 2f, glyphSize, glyphSize);
        item.AddChild(glyph);

        return item;
    }
}
