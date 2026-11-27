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
    private readonly DockLayout _layout;
    private readonly float _panelCornerRadiusDip;
    private readonly float _windowWidthDip;
    private readonly float _windowHeightDip;
    private readonly float _hoverScale;
    private readonly float _bottomMarginDip;
    private readonly HashSet<int> _hoverRegionIndices = [];
    private float _scale;
    private DockWindowPlacement _placement;
    private bool _disposed;

    private DockWindow(
        NativeWindowHost host,
        float scale,
        DockWindowPlacement placement,
        DockLayout layout,
        float panelCornerRadiusDip,
        float hoverScale,
        float bottomMarginDip)
    {
        _host = host;
        _scale = scale;
        _placement = placement;
        _layout = layout;
        _panelCornerRadiusDip = panelCornerRadiusDip;
        _windowWidthDip = layout.WindowWidth;
        _windowHeightDip = layout.WindowHeight;
        _hoverScale = hoverScale;
        _bottomMarginDip = bottomMarginDip;
        _host.Window.DpiChanged += OnWindowDpiChanged;
        ApplyWindowRegion();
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

    /// <summary>条体背景顶部在窗口客户区内的偏移，DIP。</summary>
    public float PanelTopDip => _layout.PanelTop;

    /// <summary>最近一次窗口区域是否设置成功；用于诊断透明头部是否真正从命中区域排除。</summary>
    internal bool IsWindowRegionApplied { get; private set; }

    /// <summary>
    /// 创建 Dock 窗口。窗口不自动显示，由调用方决定显示时机。
    /// 使用弹出窗口样式，并带 NoRedirectionBitmap：窗口自身不绘制背景，画面全部来自 Composition，
    /// 因此面板以外的区域是透明的，其后的桌面与窗口可以透出。
    /// </summary>
    public static DockWindow Create(DockOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        var layout = DockLayout.ArrangeDockBar(
            options.Layout,
            options.Items.Count,
            options.PanelWidthDip,
            options.PanelHeightDip);
        return Create(options, layout);
    }

    /// <summary>按已经解析好的 Dock 布局创建窗口；避免调用方与布局推导出现两套几何。</summary>
    internal static DockWindow Create(DockOptions options, DockLayout layout)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(layout);
        options.Validate();

        var display = DisplayMetrics.GetPrimary();
        var placement = DockPlacement.Compute(
            new DockWorkArea(
                display.WorkArea.Left,
                display.WorkArea.Top,
                display.WorkArea.Width,
                display.WorkArea.Height),
            display.Scale,
            layout.WindowWidth,
            layout.WindowHeight,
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
            layout,
            options.PanelCornerRadiusDip,
            options.Layout.HoverScale,
            options.BottomMarginDip);
        return window;
    }

    /// <summary>
    /// 更新当前需要露出条体上方的项目集合。集合只影响窗口区域；图标绘制与 Jelly 不受影响。
    /// 由模块在 hover 状态变化时调用，并在恢复动画结束后移除。
    /// </summary>
    internal bool SetHoverRegionIndices(IReadOnlyCollection<int> indices)
    {
        if (_disposed)
        {
            return false;
        }

        var changed = _hoverRegionIndices.Count != indices.Count;
        if (!changed)
        {
            foreach (var index in indices)
            {
                if (!_hoverRegionIndices.Contains(index))
                {
                    changed = true;
                    break;
                }
            }
        }

        if (!changed)
        {
            return IsWindowRegionApplied;
        }

        _hoverRegionIndices.Clear();
        foreach (var index in indices)
        {
            if ((uint)index < (uint)_layout.ItemCount)
            {
                _hoverRegionIndices.Add(index);
            }
        }

        ApplyWindowRegion();
        return IsWindowRegionApplied;
    }

    /// <summary>重新应用当前窗口区域，供 DPI 变化后使用。</summary>
    internal bool ReapplyWindowRegion()
    {
        if (_disposed)
        {
            return false;
        }

        ApplyWindowRegion();
        return IsWindowRegionApplied;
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
            _windowWidthDip,
            _windowHeightDip,
            _bottomMarginDip);

        Window.SetBounds(placement.X, placement.Y, placement.Width, placement.Height);
        _scale = scale;
        _placement = placement;
        ApplyWindowRegion();
        DpiChanged?.Invoke(this, new DockDpiChangedEventArgs(scale, placement));
    }

    /// <summary>
    /// 重建窗口区域：底部圆角条体 + 正在 hover、需要冒出条体顶部的项目峰值矩形。
    /// 窗口顶部其余透明区域不进入区域，因此既不会被绘制，也不会接收鼠标。
    /// </summary>
    private void ApplyWindowRegion()
    {
        var client = Window.ClientSize;
        if (client.Width <= 0 || client.Height <= 0)
        {
            IsWindowRegionApplied = false;
            return;
        }

        var baseRect = new NativeRect
        {
            Left = 0,
            Top = Math.Clamp(
                (int)MathF.Round(_layout.PanelTop * _scale),
                0,
                client.Height),
            Right = client.Width,
            Bottom = client.Height,
        };

        // 区域矩形使用窗口客户区的物理像素。峰值按实际 Jelly CenterScale 计算，额外留 2 DIP 抗锯齿余量。
        var peakScaleX = MathF.Max(_hoverScale, DockJellyParameters.Default.CenterScaleX);
        var peakScaleY = MathF.Max(_hoverScale, DockJellyParameters.Default.CenterScaleY);
        var protrusions = new List<NativeRect>(_hoverRegionIndices.Count);
        foreach (var index in _hoverRegionIndices)
        {
            var bounds = _layout.ItemBounds(index);
            var halfWidth = (bounds.Width * peakScaleX / 2f) + 4f;
            var top = bounds.Bottom - (bounds.Height * peakScaleY) - 2f;
            var rect = new NativeRect
            {
                Left = Math.Clamp((int)MathF.Floor((bounds.CenterX - halfWidth) * _scale), 0, client.Width),
                Top = Math.Clamp((int)MathF.Floor(top * _scale), 0, client.Height),
                Right = Math.Clamp((int)MathF.Ceiling((bounds.CenterX + halfWidth) * _scale), 0, client.Width),
                Bottom = Math.Clamp((int)MathF.Ceiling(bounds.Bottom * _scale), 0, client.Height),
            };

            // 只有确实越过条体顶边的矩形才需要并入；仍完全在条体内的 hover 不扩大窗口区域。
            if (rect.Top < baseRect.Top && rect.Right > rect.Left && rect.Bottom > rect.Top)
            {
                protrusions.Add(rect);
            }
        }

        var radius = Math.Clamp(
            (int)MathF.Round(_panelCornerRadiusDip * _scale),
            0,
            Math.Min(client.Width, baseRect.Bottom - baseRect.Top) / 2);
        IsWindowRegionApplied = Window.SetWindowRegion(baseRect, radius, protrusions);
    }
}
