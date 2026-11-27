namespace LeonWinDock.Dock;

/// <summary>
/// Dock 运行状态的只读快照，供诊断与测试读取。
/// 交互状态来自逻辑状态机而不是动画中的属性值，因此在动画进行中也是准确的。
/// </summary>
public sealed record DockDiagnostics
{
    /// <summary>项目数量。</summary>
    public int ItemCount { get; init; }

    /// <summary>当前悬停的项目下标，没有则为 -1。</summary>
    public int HoveredIndex { get; init; } = -1;

    /// <summary>当前按下的项目下标，没有则为 -1。</summary>
    public int PressedIndex { get; init; } = -1;

    /// <summary>按下后是否拖出了项目范围。</summary>
    public bool IsDragging { get; init; }

    /// <summary>窗口是否已创建且尚未销毁。</summary>
    public bool IsWindowCreated { get; init; }

    /// <summary>窗口是否可见。</summary>
    public bool IsWindowVisible { get; init; }

    /// <summary>合成内容是否仍绑定在窗口上。</summary>
    public bool IsCompositionAttached { get; init; }

    /// <summary>窗口句柄，窗口销毁后为 0。</summary>
    public nint WindowHandle { get; init; }

    /// <summary>窗口左上角在屏幕上的 X 坐标，物理像素。</summary>
    public int WindowLeft { get; init; }

    /// <summary>窗口左上角在屏幕上的 Y 坐标，物理像素。</summary>
    public int WindowTop { get; init; }

    /// <summary>窗口宽度，物理像素。</summary>
    public int WindowWidth { get; init; }

    /// <summary>窗口高度，物理像素。</summary>
    public int WindowHeight { get; init; }

    /// <summary>窗口所在显示器的 DPI 缩放系数。</summary>
    public float Scale { get; init; } = 1f;

    /// <summary>合成内容区的指针源是否已创建并订阅。桥接窗口下真实鼠标输入只来自这里。</summary>
    public bool IsPointerInputAttached { get; init; }

    /// <summary>启动阶段的输入路径阶段。</summary>
    public DockInputPhase InputPhase { get; init; } = DockInputPhase.IslandOnly;

    /// <summary>窗口消息临时回退当前是否处于安装状态。</summary>
    public bool IsWindowMessageFallbackActive { get; init; }

    /// <summary>是否已经收到过内容区指针输入；为 true 后不再启用窗口消息临时回退。</summary>
    public bool IslandInputObserved { get; init; }

    /// <summary>布局使用的图标边长，DIP。</summary>
    public float ItemSizeDip { get; init; }

    /// <summary>面板宽度，DIP。</summary>
    public float PanelWidthDip { get; init; }

    /// <summary>面板高度，DIP。</summary>
    public float PanelHeightDip { get; init; }

    /// <summary>最近一次有效指针事件的 X 坐标，DIP；没有坐标时为 NaN。</summary>
    public float PointerXDip { get; init; } = float.NaN;

    /// <summary>当前存活的图标节点数。</summary>
    public int IconNodeCount { get; init; }

    /// <summary>已经拥有图标的项目数。</summary>
    public int ReadyIconCount { get; init; }

    /// <summary>仍在等待 provider 结果的项目数。</summary>
    public int PendingIconCount { get; init; }

    /// <summary>当前是否仍有非默认的 Jelly 目标。</summary>
    public bool IsJellyActive { get; init; }

    /// <summary>当前 Jelly 目标快照；顺序与项目列表一致。</summary>
    public IReadOnlyList<DockJellyTarget> JellyTargets { get; init; } = Array.Empty<DockJellyTarget>();
}
