using LeonWinDock.Platform.Windows.Composition;

namespace LeonWinDock.Dock;

/// <summary>
/// Dock 的视觉树：面板、每个项目的固定布局槽、槽内的可变形容器、底板与中央符号。
/// 固定槽保持基础布局与逻辑命中区域不变；缩放、非等比形变和水平偏移只作用于槽内的可变形容器。
/// 只负责创建视觉节点和设置目标状态，不处理鼠标，也不保存交互状态。
/// 所有成员只在窗口拥有线程上调用。
/// </summary>
internal sealed class DockVisualTree : IDisposable
{
    private const float GlyphSizeDip = 18f;
    private const float GlyphSquareRadiusDip = 5f;
    private const float PlateRadiusRatio = 0.28f;

    private readonly CompositionVisualNode _panel;
    private readonly CompositionVisualNode[] _itemSlots;
    private readonly CompositionVisualNode[] _deformNodes;
    private bool _disposed;

    private DockVisualTree(
        CompositionVisualNode panel,
        CompositionVisualNode[] itemSlots,
        CompositionVisualNode[] deformNodes)
    {
        _panel = panel;
        _itemSlots = itemSlots;
        _deformNodes = deformNodes;
    }

    /// <summary>面板节点。</summary>
    public CompositionVisualNode Panel => _panel;

    /// <summary>项目容器数量。</summary>
    public int ItemCount => _itemSlots.Length;

    /// <summary>指定项目当前是否有一个尚未停止或替换的 Jelly 动画，供诊断与桌面集成测试读取。</summary>
    internal bool IsItemJellyAnimating(int index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateIndex(index);
        return _deformNodes[index].IsJellyAnimating;
    }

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
        var itemSlots = new CompositionVisualNode[layout.ItemCount];
        var deformNodes = new CompositionVisualNode[layout.ItemCount];
        var tree = new DockVisualTree(panel, itemSlots, deformNodes);

        try
        {
            composition.Root.AddChild(panel);

            for (var index = 0; index < layout.ItemCount; index++)
            {
                var (slot, deform) = CreateItem(
                    composition,
                    index,
                    layout.ItemBounds(index),
                    theme.ItemColorAt(index),
                    theme.GlyphColor);
                itemSlots[index] = slot;
                deformNodes[index] = deform;
                panel.AddChild(slot);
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
    /// 把某个项目动画过渡到单一等比缩放，目标为 1 即恢复原始尺寸。
    /// 保留此入口供旧的缩放测试使用；生产 Jelly 路径使用 <see cref="SetItemJellyTarget"/>。
    /// </summary>
    public void SetItemScaleTarget(int index, float targetScale, TimeSpan duration)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateIndex(index);
        _deformNodes[index].StartScaleAnimation(targetScale, duration);
    }

    /// <summary>
    /// 把某个项目过渡到完整的 Jelly 目标状态：非等比缩放、水平偏移和影响力。
    /// 缩放中心仍是固定槽的底边中点，因此放大时图标向上生长，底边不会被裁出面板。
    /// </summary>
    public void SetItemJellyTarget(int index, DockJellyTarget target, TimeSpan duration)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateIndex(index);
        _deformNodes[index].StartJellyAnimation(
            target.ScaleX,
            target.ScaleY,
            target.OffsetX,
            target.OffsetY,
            duration);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // 释放面板即级联释放全部固定槽与可变形容器；面板已挂在合成根节点上时，会先从根节点摘除。
        _panel.Dispose();
    }

    private void ValidateIndex(int index)
    {
        if (index < 0 || index >= _itemSlots.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }
    }

    private static (CompositionVisualNode Slot, CompositionVisualNode Deform) CreateItem(
        CompositionHost composition,
        int index,
        DockRect bounds,
        RgbaColor plateColor,
        RgbaColor glyphColor)
    {
        // 固定槽不参与缩放与偏移，保证基础布局和逻辑命中区域在视觉变形时保持稳定。
        var slot = composition.CreateContainerVisual();
        slot.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);

        // 可变形容器与槽同尺寸、同原点，缩放中心为底边中点；Jelly 只改这一层。
        var deform = composition.CreateContainerVisual();
        deform.SetBounds(0f, 0f, bounds.Width, bounds.Height);
        deform.SetCenterPoint(bounds.Width / 2f, bounds.Height);
        slot.AddChild(deform);

        var plate = composition.CreateRoundedRectangle(
            bounds.Width,
            bounds.Height,
            bounds.Width * PlateRadiusRatio,
            plateColor);
        deform.AddChild(plate);

        // 占位符号：圆形与圆角方形按项目交替，便于肉眼区分不同项目。
        var glyphSize = MathF.Min(GlyphSizeDip, bounds.Width * 0.375f);
        var glyphRatio = glyphSize / GlyphSizeDip;
        var glyphRadius = index % 2 == 0
            ? glyphSize / 2f
            : Math.Clamp(GlyphSquareRadiusDip * glyphRatio, 0f, glyphSize / 2f);

        var glyph = composition.CreateRoundedRectangle(glyphSize, glyphSize, glyphRadius, glyphColor);
        glyph.SetBounds((bounds.Width - glyphSize) / 2f, (bounds.Height - glyphSize) / 2f, glyphSize, glyphSize);
        deform.AddChild(glyph);

        return (slot, deform);
    }
}
