using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

/// <summary>
/// 在独立的 STA 线程上执行窗口与 Composition 集成测试，等待其完成并转发异常。
/// 这些测试依赖桌面会话，不属于普通单元测试。
/// </summary>
internal static class DesktopTestRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    internal static bool DesktopSessionAvailable =>
        Environment.UserInteractive && Process.GetCurrentProcess().SessionId != 0;

    internal static void Run(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        })
        {
            IsBackground = false,
            Name = "LeonWinDock.DesktopIntegrationTest",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        if (!thread.Join(Timeout))
        {
            throw new TimeoutException("桌面集成测试在限定时间内未结束，可能存在未退出的消息循环。");
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
