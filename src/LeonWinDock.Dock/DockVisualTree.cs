using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Diagnostics;
using LeonWinDock.Platform.Windows.Composition;

namespace LeonWinDock.Dock;

/// <summary>
/// Dock 的视觉树：面板、每个项目的固定布局槽、槽内的可变形容器、底板、glyph 与图标 presenter。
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
    private readonly DockItemVisual?[] _items;
    private int _dpiGeneration = 1;
    private bool _disposed;

    private DockVisualTree(CompositionVisualNode panel, DockItemVisual?[] items)
    {
        _panel = panel;
        _items = items;
    }

    /// <summary>面板节点。</summary>
    public CompositionVisualNode Panel => _panel;

    /// <summary>项目容器数量。</summary>
    public int ItemCount => _items.Length;

    /// <summary>指定项目当前是否有一个尚未停止或替换的 Jelly 动画，供诊断与桌面集成测试读取。</summary>
    internal bool IsItemJellyAnimating(int index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateIndex(index);
        return ItemAt(index).Deform.IsJellyAnimating;
    }

    internal bool IsIconReadyForTest(int index) => ItemAt(index).IsIconReady;

    internal bool IsGlyphVisibleForTest(int index) => ItemAt(index).IsGlyphVisible;

    internal bool IsPlateVisibleForTest(int index) => ItemAt(index).IsPlateVisible;

    internal int IconPixelWidthForTest(int index) => ItemAt(index).IconPixelWidth;

    internal int TargetPixelSizeForTest(int index) => ItemAt(index).TargetPixelSize;

    internal float DisplaySizeDipForTest(int index) => ItemAt(index).DisplaySizeDip;

    internal int IconNodeCount
    {
        get
        {
            var count = 0;
            foreach (var item in _items)
            {
                if (item?.IsIconReady == true)
                {
                    count++;
                }
            }

            return count;
        }
    }

    internal int ReadyIconCount => IconNodeCount;

    internal int PendingIconCount
    {
        get
        {
            var count = 0;
            foreach (var item in _items)
            {
                if (item?.IsIconPending == true)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>DPI 变化：更新每个 presenter 的目标桶与 Sprite DIP，并递增 DPI 代次。</summary>
    internal void UpdateDpi(float dpiScale, float itemSizeDip, int dpiGeneration)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (dpiGeneration <= _dpiGeneration)
        {
            throw new ArgumentOutOfRangeException(nameof(dpiGeneration), "DPI 代次必须递增。");
        }

        _dpiGeneration = dpiGeneration;
        foreach (var item in _items)
        {
            item?.UpdateDpi(dpiScale, itemSizeDip, dpiGeneration);
        }
    }

    /// <summary>按当前布局重新设置面板和项目槽的 DIP 边界，不重建视觉树。</summary>
    internal void ApplyLayout(DockLayout layout)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.ItemCount != _items.Length)
        {
            throw new ArgumentException("布局项目数量与现有视觉树不一致。", nameof(layout));
        }

        _panel.SetBounds(0f, layout.PanelTop, layout.PanelWidth, layout.PanelHeight);
        for (var index = 0; index < _items.Length; index++)
        {
            _items[index]?.ApplyLayout(layout.ItemBounds(index));
        }
    }

    /// <summary>设备丢失恢复：释放所有图标节点并恢复 glyph，随后才能释放旧 renderer。</summary>
    internal void ReleaseIconNodesForRecovery()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (var item in _items)
        {
            item?.ReleaseIconNodeForRecovery();
        }
    }

    /// <summary>设备丢失恢复：把所有 presenter 切到重建后的 renderer。</summary>
    internal void ReplaceRenderer(CompositionPngRenderer? renderer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        foreach (var item in _items)
        {
            item?.ReplaceRenderer(renderer);
        }
    }

    /// <summary>
    /// 创建整棵视觉树并挂到合成宿主的根节点。
    /// 任一步失败都会释放已创建的节点，不留下游离的视觉对象。
    /// </summary>
    public static DockVisualTree Create(
        CompositionHost composition,
        DockLayout layout,
        DockTheme theme,
        float panelCornerRadiusDip,
        IReadOnlyList<DockIconBinding>? iconBindings = null,
        IAppIconProvider? iconProvider = null,
        CompositionPngRenderer? iconRenderer = null,
        float dpiScale = 1f,
        float hoverScale = 1.3f,
        ILogSink? log = null)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(theme);

        var radius = Math.Clamp(panelCornerRadiusDip, 0f, MathF.Min(layout.PanelWidth, layout.PanelHeight) / 2f);
        var panel = composition.CreateRoundedRectangle(layout.PanelWidth, layout.PanelHeight, radius, theme.PanelColor);
        panel.SetBounds(0f, layout.PanelTop, layout.PanelWidth, layout.PanelHeight);
        var items = new DockItemVisual?[layout.ItemCount];
        var tree = new DockVisualTree(panel, items);
        var layoutGeneration = 1;
        var dpiGeneration = 1;

        try
        {
            composition.Root.AddChild(panel);

            for (var index = 0; index < layout.ItemCount; index++)
            {
                var binding = iconBindings is not null && index < iconBindings.Count
                    ? iconBindings[index]
                    : null;
                var targetPixelSize = binding is not null
                    ? DockIconTarget.Resolve(layout.ItemSize, hoverScale, dpiScale)
                    : 0;
                var item = CreateItem(
                    composition,
                    index,
                    layout.ItemBounds(index),
                    theme.ItemColorAt(index),
                    theme.GlyphColor,
                    binding,
                    iconProvider,
                    iconRenderer,
                    layoutGeneration,
                    dpiGeneration,
                    targetPixelSize,
                    layout.ItemSize,
                    dpiScale,
                    hoverScale,
                    log);
                items[index] = item;
                composition.Root.AddChild(item.Slot);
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
        ItemAt(index).Deform.StartScaleAnimation(targetScale, duration);
    }

    /// <summary>
    /// 把某个项目过渡到完整的 Jelly 目标状态：非等比缩放、水平偏移和影响力。
    /// 缩放中心仍是固定槽的底边中点，因此放大时图标向上生长，底边不会被裁出面板。
    /// </summary>
    public void SetItemJellyTarget(int index, DockJellyTarget target, TimeSpan duration)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ValidateIndex(index);
        ItemAt(index).Deform.StartJellyAnimation(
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

        // 必须先释放每个图标节点，再释放 panel；否则 panel 级联会先释放 icon wrapper。
        foreach (var item in _items)
        {
            try
            {
                item?.Dispose();
            }
            catch
            {
                // 单个图标释放失败不能阻止整棵树继续释放；真实错误由 presenter/节点层记录。
            }
        }

        _panel.Dispose();
    }

    private DockItemVisual ItemAt(int index)
    {
        var item = _items[index];
        if (item is null)
        {
            throw new InvalidOperationException($"Dock 项目 {index} 尚未创建完成。");
        }

        return item;
    }

    private void ValidateIndex(int index)
    {
        if (index < 0 || index >= _items.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }
    }

    private static DockItemVisual CreateItem(
        CompositionHost composition,
        int index,
        DockRect bounds,
        RgbaColor plateColor,
        RgbaColor glyphColor,
        DockIconBinding? binding,
        IAppIconProvider? iconProvider,
        CompositionPngRenderer? iconRenderer,
        int layoutGeneration,
        int dpiGeneration,
        int targetPixelSize,
        float displaySizeDip,
        float dpiScale,
        float hoverScale,
        ILogSink? log)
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

        DockIconPresenter? presenter = null;
        if (binding is not null)
        {
            presenter = new DockIconPresenter(
                iconRenderer,
                iconProvider,
                composition.TryScheduleOwnerThread,
                Environment.CurrentManagedThreadId,
                binding,
                layoutGeneration,
                dpiGeneration,
                targetPixelSize,
                displaySizeDip,
                dpiScale,
                hoverScale,
                deform,
                plate,
                glyph,
                log);
        }

        var item = new DockItemVisual(slot, deform, plate, glyph, presenter);
        presenter?.Start();
        return item;
    }
}
