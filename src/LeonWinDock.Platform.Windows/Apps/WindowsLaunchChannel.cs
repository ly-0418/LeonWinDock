using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>已展开环境变量的可执行文件启动请求；参数保持独立 token。</summary>
internal sealed record ExecutableLaunchRequest(
    string Target,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory);

/// <summary>
/// 平台启动通道的测试缝。所有实现方法都在持久 STA worker 上调用，不得在 UI 线程直接执行。
/// </summary>
internal interface IWindowsLaunchChannel
{
    AppLaunchResult LaunchExecutable(ExecutableLaunchRequest request);

    AppLaunchResult LaunchShell(AppLaunchKind kind, string target);

    AppLaunchResult LaunchPackaged(string appUserModelId, string? arguments);
}

/// <summary>
/// 真实 Windows 启动通道：Executable 走 Process.Start + ArgumentList，Shell 走
/// ShellExecuteExW，Packaged 走 IApplicationActivationManager。
/// </summary>
internal sealed class WindowsLaunchChannel : IWindowsLaunchChannel
{
    public AppLaunchResult LaunchExecutable(ExecutableLaunchRequest request)
    {
        try
        {
            using var process = Process.Start(CreateExecutableStartInfo(request));
            if (process is null)
            {
                return LaunchFailureMapper.MapUnexpected(
                    new InvalidOperationException("Process.Start returned null."),
                    AppLaunchKind.Executable);
            }

            return AppLaunchResult.Started(process.Id);
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"LeonWinDock executable launch failed: {exception}");
            return LaunchFailureMapper.MapException(exception, AppLaunchKind.Executable);
        }
    }

    public AppLaunchResult LaunchShell(AppLaunchKind kind, string target)
    {
        try
        {
            var result = ShellExecuteInterop.Execute(target);
            if (!result.Success)
            {
                return LaunchFailureMapper.MapShell(result.LastError, result.InstApp, kind);
            }

            return AppLaunchResult.Started(result.ProcessId);
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"LeonWinDock shell launch failed: {exception}");
            return LaunchFailureMapper.MapException(exception, kind);
        }
    }

    public AppLaunchResult LaunchPackaged(string appUserModelId, string? arguments)
    {
        try
        {
            var result = ApplicationActivationInterop.Activate(appUserModelId, arguments);
            if (result.HResult < 0)
            {
                return LaunchFailureMapper.MapActivation(result.HResult);
            }

            return AppLaunchResult.Started(ToProcessId(result.ProcessId));
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"LeonWinDock packaged launch failed: {exception}");
            return LaunchFailureMapper.MapException(exception, AppLaunchKind.PackagedApplication);
        }
    }

    internal static ProcessStartInfo CreateExecutableStartInfo(ExecutableLaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var startInfo = new ProcessStartInfo(request.Target)
        {
            UseShellExecute = false,
        };

        foreach (var token in request.Arguments)
        {
            startInfo.ArgumentList.Add(token);
        }

        if (request.WorkingDirectory is not null)
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        return startInfo;
    }

    private static int? ToProcessId(uint processId) =>
        processId == 0 ? null : processId <= int.MaxValue ? (int)processId : null;
}
