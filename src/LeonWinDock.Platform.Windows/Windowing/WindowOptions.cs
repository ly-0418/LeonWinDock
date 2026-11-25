using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Windowing;

/// <summary>原生窗口的创建参数。</summary>
public sealed class WindowOptions
{
    /// <summary>窗口标题。</summary>
    public string Title { get; init; } = "LeonWinDock";

    /// <summary>窗口宽度（物理像素，包含非工作区）。</summary>
    public int Width { get; init; } = 800;

    /// <summary>窗口高度（物理像素，包含非工作区）。</summary>
    public int Height { get; init; } = 600;

    /// <summary>窗口左上角 X 坐标（物理像素）；为 null 时由系统决定。</summary>
    public int? X { get; init; }

    /// <summary>窗口左上角 Y 坐标（物理像素）；为 null 时由系统决定。</summary>
    public int? Y { get; init; }

    /// <summary>窗口样式。</summary>
    public WindowStyle Style { get; init; } = WindowStyle.OverlappedWindow;

    /// <summary>扩展窗口样式，默认无。</summary>
    public ExtendedWindowStyle ExtendedStyle { get; init; }

    /// <summary>窗口类名；为 null 时使用平台默认类名。</summary>
    public string? ClassName { get; init; }

    internal void Validate()
    {
        if (Width <= 0 || Height <= 0)
        {
            throw new ArgumentException("窗口宽高必须为正数。", nameof(Width));
        }
    }
}
