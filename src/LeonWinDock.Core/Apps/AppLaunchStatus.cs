namespace LeonWinDock.Core.Apps;

/// <summary>一次启动请求的稳定结果状态。</summary>
public enum AppLaunchStatus
{
    /// <summary>平台已实际发起启动；不保证目标进程长期存活。</summary>
    Started = 0,

    /// <summary>结构校验或平台启动失败。</summary>
    Failed = 1,

    /// <summary>当前明确不支持的启动方式，目前仅用于 <see cref="AppLaunchKind.BuiltInCommand"/>。</summary>
    Unsupported = 2,
}
