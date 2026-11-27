using LeonWinDock.Platform.Windows.Display;
using LeonWinDock.Platform.Windows.Interop;
using LeonWinDock.Platform.Windows.Windowing;

namespace LeonWinDock.Dock;

/// <summary>DPI 变化后的新缩放与重新计算的窗口布局，物理像素。</summary>
internal sealed class DockDpiChangedEventArgs(float scale, DockWindowPlacement placement) : EventArgs
{
    public float Scale { get; } = scale;

    public DockWindowPlacement Placement { get; } = placement;
}

/// <summary>
/// Dock 窗口的生命周期：创建无边框弹出窗口、按所在显示器工作区定位、持有窗口宿主并在释放时销毁。
/// 不包含任何 Dock 业务，也不处理消息；收到 WM_DPICHANGED 时只更新窗口几何并通知 Dock。
/// </summary>
internal sealed class DockWindow : IDisposable
{
    private readonly NativeWindowHost _host;
    private readonly float _panelWidthDip;
    private readonly float _panelHeightDip;
    private readonly float _bottomMarginDip;
    private float _scale;
    private DockWindowPlacement _placement;
    private bool _disposed;

    private DockWindow(
        NativeWindowHost host,
        float scale,
        DockWindowPlacement placement,
        float panelWidthDip,
        float panelHeightDip,
        float bottomMarginDip)
    {
        _host = host;
        _scale = scale;
        _placement = placement;
        _panelWidthDip = panelWidthDip;
        _panelHeightDip = panelHeightDip;
        _bottomMarginDip = bottomMarginDip;
        _host.Window.DpiChanged += OnWindowDpiChanged;
    }

    /// <summary>底层原生窗口。</summary>
    public NativeWindow Window => _host.Window;

    /// <summary>窗口句柄。</summary>
    public nint Handle => _host.Window.Handle;

    /// <summary>窗口当前所在显示器的 DPI 缩放系数。</summary>
    public float Scale => _scale;

    /// <summary>窗口当前位置与尺寸，物理像素；DPI 变化后会更新。</summary>
    public DockWindowPlacement Placement => _placement;

    /// <summary>DPI 变化且窗口几何已更新后触发，只在拥有线程上执行。</summary>
    public event EventHandler<DockDpiChangedEventArgs>? DpiChanged;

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
        var placement = DockPlacement.Compute(
            new DockWorkArea(
                display.WorkArea.Left,
                display.WorkArea.Top,
                display.WorkArea.Width,
                display.WorkArea.Height),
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

        var window = new DockWindow(
            host,
            display.Scale,
            placement,
            options.PanelWidthDip,
            options.PanelHeightDip,
            options.BottomMarginDip);
        return window;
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
        _host.Window.DpiChanged -= OnWindowDpiChanged;
        _host.Dispose();
    }

    /// <summary>
    /// 测试入口：不经过原生 WM_DPICHANGED，直接走窗口的 DPI 更新与 Dock 通知路径。
    /// Windows App SDK 的窗口子类对合成窗口上的合成 WM_DPICHANGED 会 fail-fast，因此集成测试使用此入口。
    /// </summary>
    internal void ApplyDpiForTest(int dpi)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);

        OnWindowDpiChanged(this, new DpiChangedEventArgs((uint)dpi, default));
    }

    private void OnWindowDpiChanged(object? sender, DpiChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        var display = DisplayMetrics.GetForWindow(Handle);
        var scale = e.Dpi > 0 ? e.Dpi / 96f : display.Scale;
        if (!float.IsFinite(scale) || scale <= 0f)
        {
            scale = display.Scale;
        }

        var placement = DockPlacement.Compute(
            new DockWorkArea(
                display.WorkArea.Left,
                display.WorkArea.Top,
                display.WorkArea.Width,
                display.WorkArea.Height),
            scale,
            _panelWidthDip,
            _panelHeightDip,
            _bottomMarginDip);

        Window.SetBounds(placement.X, placement.Y, placement.Width, placement.Height);
        _scale = scale;
        _placement = placement;
        DpiChanged?.Invoke(this, new DockDpiChangedEventArgs(scale, placement));
    }
}
