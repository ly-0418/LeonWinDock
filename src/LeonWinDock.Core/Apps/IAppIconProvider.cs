namespace LeonWinDock.Core.Apps;

/// <summary>
/// 平台中立的图标提供器契约。实现可以从任意线程调用，但不得把 Windows、
/// WinRT、Composition 或 Shell 类型暴露到 Core。
/// </summary>
public interface IAppIconProvider
{
    /// <summary>
    /// 获取指定应用图标。正常失败通过 <see cref="AppIconResult.Failure"/> 返回，
    /// 不抛出预期异常；取消通过 <see cref="OperationCanceledException"/> 传播。
    /// </summary>
    Task<AppIconResult> GetIconAsync(
        AppIconRequest request,
        CancellationToken cancellationToken = default);
}
