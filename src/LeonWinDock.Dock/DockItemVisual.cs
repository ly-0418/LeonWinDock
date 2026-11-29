using LeonWinDock.Platform.Windows.Composition;

namespace LeonWinDock.Dock;

/// <summary>
/// 一个 Dock 项目的视觉项：固定槽、可变形容器、底板、glyph 与图标 presenter。
/// 释放时先释放 presenter/icon node，再释放槽；不能依赖 panel 的级联释放清理图标资源。
/// </summary>
internal sealed class DockItemVisual : IDisposable
{
    private readonly CompositionVisualNode _slot;
    private readonly CompositionVisualNode _deform;
    private readonly CompositionVisualNode _plate;
    private readonly CompositionVisualNode _glyph;
    private readonly DockIconPresenter? _presenter;
    private bool _disposed;

    internal DockItemVisual(
        CompositionVisualNode slot,
        CompositionVisualNode deform,
        CompositionVisualNode plate,
        CompositionVisualNode glyph,
        DockIconPresenter? presenter)
    {
        _slot = slot;
        _deform = deform;
        _plate = plate;
        _glyph = glyph;
        _presenter = presenter;
    }

    internal CompositionVisualNode Slot => _slot;

    internal CompositionVisualNode Deform => _deform;

    internal CompositionVisualNode Plate => _plate;

    internal CompositionVisualNode Glyph => _glyph;

    internal DockIconPresenter? Presenter => _presenter;

    internal bool IsIconReady => _presenter?.HasNode ?? false;

    internal bool IsGlyphVisible => _presenter?.IsGlyphVisible ?? true;

    internal bool IsPlateVisible => _presenter?.IsPlateVisible ?? true;

    internal bool IsIconPending => _presenter?.IsPending ?? false;

    internal int IconPixelWidth => _presenter?.PixelWidth ?? 0;

    internal int TargetPixelSize => _presenter?.TargetPixelSize ?? 0;

    internal float DisplaySizeDip => _presenter?.DisplaySizeDip ?? 0f;

    internal void UpdateDpi(float dpiScale, float displaySizeDip, int dpiGeneration)
        => _presenter?.UpdateDpi(dpiScale, displaySizeDip, dpiGeneration);

    internal void UpdateLayout(int layoutGeneration, float displaySizeDip)
        => _presenter?.UpdateLayout(layoutGeneration, displaySizeDip);

    internal void ApplyLayout(DockRect bounds)
    {
        _slot.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        _deform.SetBounds(0f, 0f, bounds.Width, bounds.Height);
        _deform.SetCenterPoint(bounds.Width / 2f, bounds.Height);
    }

    internal void ReleaseIconNodeForRecovery()
        => _presenter?.ReleaseIconNodeForRecovery();

    internal void ReplaceRenderer(CompositionPngRenderer? renderer)
        => _presenter?.ReplaceRenderer(renderer);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // presenter 先断开/释放 icon node；随后 slot 的级联释放只处理 plate/glyph。
        try
        {
            _presenter?.Dispose();
        }
        finally
        {
            _slot.Dispose();
        }
    }
}
