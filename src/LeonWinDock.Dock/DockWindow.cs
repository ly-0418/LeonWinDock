using LeonWinDock.Platform.Windows.Display;
using LeonWinDock.Platform.Windows.Interop;
using LeonWinDock.Platform.Windows.Windowing;

namespace LeonWinDock.Dock;

/// <summary>
/// Dock 窗口的生命周期：创建无边框弹出窗口、按主显示器工作区定位、持有窗口宿主并在释放时销毁。
/// 不包含任何 Dock 业务，也不处理消息。
/// </summary>
internal sealed class DockWindow : IDisposable
{
    private readonly NativeWindowHost _host;
    private readonly float _scale;
    private bool _disposed;

    private DockWindow(NativeWindowHost host, float scale, DockWindowPlacement placement)
    {
        _host = host;
        _scale = scale;
        Placement = placement;
    }

    /// <summary>底层原生窗口。</summary>
    public NativeWindow Window => _host.Window;

    /// <summary>窗口句柄。</summary>
    public nint Handle => _host.Window.Handle;

    /// <summary>窗口所在显示器的 DPI 缩放系数。</summary>
    public float Scale => _scale;

    /// <summary>创建窗口时计算出的屏幕位置与尺寸，物理像素。</summary>
    public DockWindowPlacement Placement { get; }

    /// <summary>窗口客户区宽度，DIP。</summary>
    public float ClientWidthDip => DipScale.ToDip(Window.ClientSize.Width, _scale);

    /// <summary>窗口客户区高度，DIP。</summary>
    public float ClientHeightDip => DipScale.ToDip(Window.ClientSize.Height, _scale);

    /// <summary>
    /// 创建 Dock 窗口。窗口不自动显示，由调用方决定显示时机。
    /// 使用弹出窗口样式，并带 NoRedirectionBitmap：窗口自身不绘制背景，画面全部来自 Composition，
    /// 因此面板以外的区域是透明的，其后的桌面与窗口可以透出。
    /// </summary>
    public static DockWindow Create(DockOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        var display = DisplayMetrics.GetPrimary();
        var workArea = display.WorkArea;
        var placement = DockPlacement.Compute(
            new DockWorkArea(workArea.Left, workArea.Top, workArea.Width, workArea.Height),
            display.Scale,
            options.PanelWidthDip,
            options.PanelHeightDip,
            options.BottomMarginDip);

        var extendedStyle = ExtendedWindowStyle.NoRedirectionBitmap
            | ExtendedWindowStyle.ToolWindow
            | ExtendedWindowStyle.NoActivate;
        if (options.TopMost)
        {
            extendedStyle |= ExtendedWindowStyle.TopMost;
        }

        var host = NativeWindowHost.Create(new WindowOptions
        {
            Title = options.WindowTitle,
            Style = WindowStyle.Popup,
            ExtendedStyle = extendedStyle,
            X = placement.X,
            Y = placement.Y,
            Width = placement.Width,
            Height = placement.Height,
        });

        return new DockWindow(host, display.Scale, placement);
    }

    /// <summary>显示窗口。</summary>
    public void Show() => _host.Show();

    /// <summary>隐藏窗口。</summary>
    public void Hide() => Window.Hide();

    /// <summary>请求关闭窗口，可从任意线程调用。</summary>
    public bool RequestClose() => _host.RequestClose();

    /// <summary>在当前线程运行窗口消息循环，直到窗口关闭。返回消息循环的退出码。</summary>
    public int RunMessageLoop() => _host.RunMessageLoop();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _host.Dispose();
    }
}
