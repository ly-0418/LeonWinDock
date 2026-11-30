namespace LeonWinDock.Core.Apps;

/// <summary>
/// 运行状态事实的稳定程度。UI 只使用 <see cref="AppRuntimeItemState.IsRunning"/> 和
/// <see cref="AppRuntimeItemState.WindowCount"/>；该枚举用于诊断、降级和测试。
/// </summary>
public enum AppRuntimeStatus
{
    /// <summary>尚无快照，或目标尚未被解析。</summary>
    Unknown,

    /// <summary>当前快照确认至少有一个有效应用窗口。</summary>
    Running,

    /// <summary>当前快照确认没有有效应用窗口。</summary>
    Stopped,

    /// <summary>本次刷新失败，保留上一次可用状态。</summary>
    Stale,

    /// <summary>监视器不可用，没有可用快照。</summary>
    Unavailable,

    /// <summary>身份存在歧义，不能安全点亮。</summary>
    Ambiguous,

    /// <summary>进程/窗口存在但查询权限不足。</summary>
    AccessDenied,
}

/// <summary>监视器整体健康状态。</summary>
public enum AppRuntimeMonitorHealth
{
    /// <summary>快照和事件源均正常。</summary>
    Healthy,

    /// <summary>WinEvent 钩子不可用，已降级为轮询。</summary>
    HookDegraded,

    /// <summary>窗口枚举失败，当前快照可能陈旧。</summary>
    EnumerationDegraded,

    /// <summary>监视器线程/快照源不可用。</summary>
    Unavailable,
}

/// <summary>屏幕坐标矩形，物理像素。</summary>
public readonly record struct AppWindowBounds(int X, int Y, int Width, int Height);

/// <summary>
/// 一个有效应用窗口的只读快照。NativeHandle 是不透明值，供后续窗口预览使用；
/// Core 不引入 HWND 类型，也不把句柄当作生命周期所有权。
/// </summary>
public sealed record AppRuntimeWindow(
    long NativeHandle,
    int ProcessId,
    string Title,
    AppWindowBounds Bounds,
    bool IsMinimized,
    bool IsVisible,
    bool IsCloaked,
    string? Aumid);

/// <summary>一个 Dock item 的运行状态快照。</summary>
public sealed record AppRuntimeItemState(
    int ItemIndex,
    bool IsRunning,
    int WindowCount,
    IReadOnlyList<AppRuntimeWindow> Windows,
    AppRuntimeStatus Status,
    long Revision,
    DateTimeOffset ObservedAt);

/// <summary>一次完整、不可变的运行状态快照。</summary>
public sealed record AppRuntimeSnapshot(
    IReadOnlyList<AppRuntimeItemState> Items,
    long Revision,
    DateTimeOffset ObservedAt,
    bool IsStale,
    AppRuntimeMonitorHealth Health)
{
    /// <summary>启动前的空快照；没有目标状态，UI 应保持全灭。</summary>
    public static AppRuntimeSnapshot Empty { get; } = new(
        Items: Array.Empty<AppRuntimeItemState>(),
        Revision: 0,
        ObservedAt: DateTimeOffset.MinValue,
        IsStale: true,
        Health: AppRuntimeMonitorHealth.Unavailable);
}

/// <summary>
/// 对一个 Dock item 的监视目标。Aumid 仅对 packaged 目标非空；Win32 目标使用
/// 展开环境变量后的 LaunchTarget 路径。
/// </summary>
public sealed record AppRuntimeTarget(
    int ItemIndex,
    AppItemKind Kind,
    string LaunchTarget,
    string? Aumid);

/// <summary>快照变化事件。事件可能在 monitor 线程触发，消费者必须自行调度到 owner thread。</summary>
public sealed class AppRuntimeSnapshotChangedEventArgs : EventArgs
{
    public AppRuntimeSnapshotChangedEventArgs(AppRuntimeSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Snapshot = snapshot;
    }

    /// <summary>新的不可变快照。</summary>
    public AppRuntimeSnapshot Snapshot { get; }
}

/// <summary>
/// 运行状态监视器契约。StartAsync 安装事件源并启动后台快照；首个快照可能稍后通过
/// Changed 事件送达。实现不得在 UI 线程同步枚举窗口或等待进程。
/// </summary>
public interface IAppRuntimeMonitor : IAsyncDisposable
{
    /// <summary>最近一次不可变快照；启动前为 <see cref="AppRuntimeSnapshot.Empty"/>。</summary>
    AppRuntimeSnapshot Current { get; }

    /// <summary>快照的状态/计数/健康值发生变化时触发；相同快照不重复触发。</summary>
    event EventHandler<AppRuntimeSnapshotChangedEventArgs>? Changed;

    /// <summary>启动监视。可重复调用；实现必须快速返回，不阻塞调用线程。</summary>
    Task StartAsync(
        IReadOnlyList<AppRuntimeTarget> targets,
        CancellationToken cancellationToken = default);

    /// <summary>停止监视并释放事件源；可重复调用。</summary>
    Task StopAsync(CancellationToken cancellationToken = default);
}
