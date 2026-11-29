using System.Runtime.InteropServices;
using System.Text;
using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Diagnostics;
using LeonWinDock.Dock;
using LeonWinDock.Platform.Windows.Apps;
using LeonWinDock.Platform.Windows.Configuration;
using LeonWinDock.Platform.Windows.Display;
using LeonWinDock.Platform.Windows.Interop;
using LeonWinDock.Platform.Windows.Windowing;
using LeonWinDock.Shell.Configuration;

namespace LeonWinDock.Shell;

/// <summary>
/// 主程序入口：装配配置生命周期、Dock 模块和窗口消息循环，窗口关闭后退出。
/// 本阶段只接入配置生命周期与 Dock 原型：不隐藏任务栏、不修改系统设置、不请求管理员权限，
/// 也不包含 TopBar 与设置中心。Dock 仍使用占位项目，不消费配置。
/// </summary>
internal static class Program
{
    private const int StartupFailureExitCode = 1;
    private const string LogCategory = "Shell";

    [STAThread]
    private static int Main(string[] args)
    {
        using var log = new FileLogSink(ReadOptionValue(args, "--log-file"));
        DockConfigurationCoordinator? configurationCoordinator = null;
        WindowsAppIconProvider? iconProvider = null;
        WindowsAppLauncher? launcher = null;
        DockModule? dock = null;
        NativeWindowHost? diagnosticWindow = null;
        var diagnosticMode = HasOption(args, "--diagnostic-dpi");

        try
        {
            // 必须在创建任何窗口之前声明 DPI 感知，之后的窗口坐标才是真实的物理像素。
            var awareness = DpiAwareness.TryEnablePerMonitorV2();
            log.Write(LogLevel.Information, LogCategory, $"DPI 感知级别：{awareness}。");

            // 守护：在线 WM_DPICHANGED 依赖 PMv2；GetAwarenessFromDpiAwarenessContext
            // 只能得到“每显示器”，必须再用上下文等价比较确认不是 PMv1。
            if (DpiAwareness.DescribeCurrentContext() != "PerMonitorV2")
            {
                log.Write(LogLevel.Error, LogCategory, "DPI 感知守护失败：当前线程不是 PerMonitorV2，拒绝继续启动。");
                return StartupFailureExitCode;
            }

            if (diagnosticMode)
            {
                log.Write(
                    LogLevel.Information,
                    "DpiDiag",
                    $"启动诊断：SetProcessDpiAwarenessContext 成功={DpiAwareness.LastRequestSucceeded}，"
                    + $"线程上下文={DpiAwareness.DescribeCurrentContext()}，"
                    + $"GetAwareness={awareness}，GetDpiForSystem={DisplayMetrics.GetSystemDpi()}。");
            }

            if (diagnosticMode)
            {
                // 同一进程、同一消息循环的无 Composition 对照窗口：若它收到 WM_DPICHANGED，
                // 而 Dock 窗口没有，则问题在 App SDK 桥接/窗口子类，而不是系统未发送消息。
                diagnosticWindow = NativeWindowHost.Create(new WindowOptions
                {
                    Title = "LeonWinDock DPI 对照窗口（无 Composition）",
                    Width = 320,
                    Height = 96,
                    X = 120,
                    Y = 120,
                });
                diagnosticWindow.Window.MessageTrace += (_, e) =>
                    LogMessageTrace(log, "DpiDiag/Plain", e);
                diagnosticWindow.Window.DpiChanged += (_, e) =>
                    log.Write(
                        LogLevel.Information,
                        "DpiDiag/Plain",
                        $"DPI 变化事件：新 DPI={e.Dpi}，建议矩形={DescribeRect(e.SuggestedBounds)}。");
                diagnosticWindow.Show();
                log.Write(
                    LogLevel.Information,
                    "DpiDiag/Plain",
                    $"对照窗口已创建：hwnd={diagnosticWindow.Window.Handle}，"
                    + $"窗口上下文={DpiAwareness.DescribeWindowContext(diagnosticWindow.Window.Handle)}，"
                    + $"GetDpiForWindow={DisplayMetrics.GetWindowDpi(diagnosticWindow.Window.Handle)}。");
            }

            configurationCoordinator = new DockConfigurationCoordinator(
                new DockConfigurationStore(),
                log);
            var configurationState = configurationCoordinator
                .InitializeAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            LogConfigurationState(log, configurationState);
            if (!configurationState.IsInitialized)
            {
                return StartupFailureExitCode;
            }

            // Shell 是唯一 provider 与 launcher 的所有者；Dock 只消费 Core 契约。
            iconProvider = new WindowsAppIconProvider();
            var appLauncher = new WindowsAppLauncher();
            launcher = appLauncher;
            var prototypes = ShellIconBindings.CreatePrototypeItems();
            var bindings = prototypes.Select(item => item.Binding).ToArray();
            dock = new DockModule(
                new DockOptions { WindowTitle = "LeonWinDock Dock 原型（右键面板退出）" },
                log,
                iconProvider,
                bindings);

            // async void 只用于 UI 事件入口；所有异常必须在这里被捕获，不能逃逸到消息循环。
            dock.ItemInvoked += (_, e) => OnDockItemInvoked(log, appLauncher, prototypes, e);

            // 原型阶段没有菜单与设置入口：在面板上点击右键即关闭 Dock 并退出进程。
            dock.ContextMenuRequested += (_, _) => dock.RequestClose();

            try
            {
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                log.Write(LogLevel.Error, LogCategory, $"Dock 启动失败：{exception}");
                return StartupFailureExitCode;
            }

            var windowContext = DpiAwareness.DescribeWindowContext(dock.GetDiagnostics().WindowHandle);
            if (windowContext != "PerMonitorV2")
            {
                log.Write(LogLevel.Error, LogCategory, $"DPI 感知守护失败：Dock 窗口上下文为 {windowContext}，拒绝继续运行。");
                dock.RequestClose();
                return StartupFailureExitCode;
            }

            if (diagnosticMode)
            {
                dock.WindowMessageTrace += (_, e) => LogMessageTrace(log, "DpiDiag/Dock", e);
                var diagnostics = dock.GetDiagnostics();
                log.Write(
                    LogLevel.Information,
                    "DpiDiag/Dock",
                    $"Dock 已创建：hwnd={diagnostics.WindowHandle}，"
                    + $"窗口上下文={DpiAwareness.DescribeWindowContext(diagnostics.WindowHandle)}，"
                    + $"GetDpiForWindow={DisplayMetrics.GetWindowDpi(diagnostics.WindowHandle)}，"
                    + $"窗口矩形={diagnostics.WindowWidth}×{diagnostics.WindowHeight}，缩放={diagnostics.Scale:0.##}。");
            }

            dock.Show();
            return dock.RunMessageLoop();
        }
        catch (OperationCanceledException exception)
        {
            log.Write(LogLevel.Warning, LogCategory, $"配置生命周期初始化被取消：{exception.Message}");
            return StartupFailureExitCode;
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Error, LogCategory, $"Shell 启动失败：{exception}");
            return StartupFailureExitCode;
        }
        finally
        {
            // 顺序固定：先结束 Dock，再等待 launcher 当前启动 job，再异步释放图标 provider，最后释放配置协调器。
            if (diagnosticWindow is not null)
            {
                try
                {
                    diagnosticWindow.Dispose();
                }
                catch (Exception exception)
                {
                    log.Write(LogLevel.Error, "DpiDiag/Plain", $"对照窗口关闭失败：{exception.Message}");
                }
            }

            if (dock is not null)
            {
                try
                {
                    dock.Dispose();
                }
                catch (Exception exception)
                {
                    log.Write(LogLevel.Error, LogCategory, $"Dock 关闭失败：{exception}");
                }
            }

            if (launcher is not null)
            {
                try
                {
                    // 先停止新请求并等待当前启动 job；不终止已经启动的用户应用。
                    launcher.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
                catch (Exception exception)
                {
                    log.Write(LogLevel.Error, LogCategory, $"Launcher 关闭失败：{exception}");
                }
            }

            if (iconProvider is not null)
            {
                try
                {
                    iconProvider.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
                catch (Exception exception)
                {
                    log.Write(LogLevel.Error, LogCategory, $"图标 provider 关闭失败：{exception}");
                }
            }

            if (configurationCoordinator is not null)
            {
                try
                {
                    // 关闭阶段位于消息循环之后；取消并等待仍在执行的配置操作，不阻塞 UI。
                    configurationCoordinator.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
                catch (Exception exception)
                {
                    log.Write(LogLevel.Error, LogCategory, $"配置协调器关闭失败：{exception}");
                }
            }
        }
    }

    private static async void OnDockItemInvoked(
        ILogSink log,
        WindowsAppLauncher launcher,
        IReadOnlyList<ShellIconBindings.ShellIconPrototypeItem> prototypes,
        DockItemInvokedEventArgs e)
    {
        try
        {
            var descriptor = ShellIconBindings.ResolveLaunch(prototypes, e.Index);
            if (descriptor is null)
            {
                log.Write(
                    LogLevel.Debug,
                    LogCategory,
                    $"Dock 项目 {e.Index} 没有启动描述，按原型 v1 规则忽略。");
                return;
            }

            var result = await launcher
                .LaunchAsync(descriptor, CancellationToken.None)
                .ConfigureAwait(false);

            switch (result.Status)
            {
                case AppLaunchStatus.Started:
                    log.Write(
                        LogLevel.Information,
                        LogCategory,
                        $"Dock 项目 {e.Index} 已启动：Kind={descriptor.Kind}，PID={DescribePid(result.ProcessId)}。");
                    break;

                case AppLaunchStatus.Unsupported:
                    log.Write(
                        LogLevel.Debug,
                        LogCategory,
                        $"Dock 项目 {e.Index} 的启动方式当前不支持：{result.Failure?.Message ?? "无说明"}。");
                    break;

                case AppLaunchStatus.Failed:
                    log.Write(
                        LogLevel.Warning,
                        LogCategory,
                        $"Dock 项目 {e.Index} 启动失败：Kind={result.Failure?.Kind ?? AppLaunchFailureKind.Unknown}，"
                        + $"Message={result.Failure?.Message ?? "无说明"}。");
                    break;
            }
        }
        catch (OperationCanceledException exception)
        {
            log.Write(LogLevel.Debug, LogCategory, $"Dock 启动请求被取消：{exception.Message}。");
        }
        catch (Exception exception)
        {
            // 稳定日志只保留异常类型；完整异常仅进调试级别，避免把路径/参数写进告警。
            log.Write(
                LogLevel.Error,
                LogCategory,
                $"Dock 启动处理失败：{exception.GetType().Name}，HRESULT=0x{exception.HResult:X8}。");
            log.Write(LogLevel.Debug, LogCategory, $"Dock 启动处理完整异常：{exception}");
        }
    }

    private static string DescribePid(int? processId)
        => processId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null";

    private static void LogConfigurationState(ILogSink log, ShellConfigurationState state)
    {
        if (!state.IsInitialized)
        {
            log.Write(
                LogLevel.Error,
                LogCategory,
                $"配置初始化未完成：{state.Status}，错误 {state.Error?.Code ?? "NONE"}：{state.Error?.Message ?? "无错误详情"}。");
            return;
        }

        log.Write(
            LogLevel.Information,
            LogCategory,
            $"配置初始化完成：{state.Status}，Revision={state.Revision}。");

        if (state.IsRecoveredFromBackup)
        {
            log.Write(
                LogLevel.Warning,
                LogCategory,
                "配置从备份恢复；主文件未自动重写，下一次显式保存才会写入新主文件。");
        }

        if (state.HasRevisionConflict)
        {
            log.Write(
                LogLevel.Warning,
                LogCategory,
                "配置初始化期间发生 RevisionConflict，已重新加载磁盘最新配置；未使用旧 Revision 覆盖。");
        }
    }

    private static string? ReadOptionValue(string[] args, string name)
    {
        for (var index = 0; index < args.Length - 1; index++)
        {
            if (string.Equals(args[index], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[index + 1];
            }
        }

        return null;
    }

    private static bool HasOption(string[] args, string name)
    {
        foreach (var argument in args)
        {
            if (string.Equals(argument, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void LogMessageTrace(ILogSink log, string target, WindowMessageTraceEventArgs e)
    {
        var rect = string.Empty;
        if (e.Message == 0x02E0 && e.LParam != 0)
        {
            var left = Marshal.ReadInt32(e.LParam, 0);
            var top = Marshal.ReadInt32(e.LParam, 4);
            var right = Marshal.ReadInt32(e.LParam, 8);
            var bottom = Marshal.ReadInt32(e.LParam, 12);
            rect = $"，建议矩形=({left},{top})-({right},{bottom})";
        }

        log.Write(
            LogLevel.Information,
            "DpiDiag",
            $"{target} {e.Phase} {MessageName(e.Message)}，wParam=0x{e.WParam.ToInt64():X}，"
            + $"lParam=0x{e.LParam.ToInt64():X}，GetDpiForWindow={e.Dpi}{rect}。");
    }

    private static string MessageName(uint message)
        => message switch
        {
            0x02E0 => "WM_DPICHANGED",
            0x02E2 => "WM_DPICHANGED_BEFOREPARENT",
            0x02E3 => "WM_DPICHANGED_AFTERPARENT",
            0x007E => "WM_DISPLAYCHANGE",
            0x001A => "WM_SETTINGCHANGE",
            _ => $"0x{message:X4}",
        };

    private static string DescribeRect(NativeRect rect)
        => $"({rect.Left},{rect.Top})-({rect.Right},{rect.Bottom})";

    /// <summary>
    /// 把日志写入指定文件。未指定路径时不产生任何输出。
    /// 实现放在 Shell：日志落地属于主程序的装配职责，模块只依赖 Core 的日志契约。
    /// </summary>
    private sealed class FileLogSink : ILogSink, IDisposable
    {
        private readonly object _gate = new();
        private StreamWriter? _writer;

        internal FileLogSink(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            _writer = new StreamWriter(fullPath, append: false, Encoding.UTF8) { AutoFlush = true };
        }

        public void Write(LogLevel level, string category, string message)
        {
            var writer = _writer;
            if (writer is null)
            {
                return;
            }

            lock (_gate)
            {
                writer.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{level}] {category}: {message}");
            }
        }

        public void Dispose()
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}
