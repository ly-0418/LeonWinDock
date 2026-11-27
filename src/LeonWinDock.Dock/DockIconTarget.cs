namespace LeonWinDock.Dock;

/// <summary>按设计 §5.3 计算图标目标像素桶。</summary>
internal static class DockIconTarget
{
    private static readonly int[] Buckets = [32, 48, 64, 96, 128, 192, 256];

    internal static int Resolve(float arrangedItemSizeDip, float hoverScale, float dpiScale)
    {
        if (!float.IsFinite(arrangedItemSizeDip) || arrangedItemSizeDip <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(arrangedItemSizeDip), "布局图标尺寸必须为正数。");
        }

        if (!float.IsFinite(hoverScale) || hoverScale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(hoverScale), "悬停缩放必须为正数。");
        }

        if (!float.IsFinite(dpiScale) || dpiScale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(dpiScale), "DPI 缩放必须为正数。");
        }

        var requiredPx = (int)MathF.Ceiling(arrangedItemSizeDip * hoverScale * dpiScale);
        foreach (var bucket in Buckets)
        {
            if (bucket >= requiredPx)
            {
                return bucket;
            }
        }

        return Buckets[^1];
    }
}
