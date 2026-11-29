namespace LeonWinDock.Core.Apps;

/// <summary>
/// 启动一个结构化应用描述。实现必须从调用线程快速返回，不得在 UI 线程同步执行
/// 文件系统探测、Shell/COM 调用或进程创建。
/// </summary>
public interface IAppLauncher
{
    /// <summary>
    /// 请求启动。正常失败通过 <see cref="AppLaunchResult.Failure"/> 返回；取消通过
    /// <see cref="OperationCanceledException"/> 传播。只保证在实际启动 API 调用前可取消，
    /// 启动调用开始后取消不会终止已经启动的进程。
    /// </summary>
    Task<AppLaunchResult> LaunchAsync(
        AppLaunchDescriptor descriptor,
        CancellationToken cancellationToken = default);
}
