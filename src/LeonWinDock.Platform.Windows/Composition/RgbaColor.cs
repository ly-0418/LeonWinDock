using Windows.UI;

namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>平台无关的 8 位 RGBA 颜色。</summary>
public readonly struct RgbaColor(byte red, byte green, byte blue, byte alpha = 255)
{
    public byte Red { get; } = red;

    public byte Green { get; } = green;

    public byte Blue { get; } = blue;

    public byte Alpha { get; } = alpha;

    internal Color ToWindowsColor() => Color.FromArgb(Alpha, Red, Green, Blue);
}
