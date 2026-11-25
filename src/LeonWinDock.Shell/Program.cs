using System.Text;
using LeonWinDock.Core.Diagnostics;
using LeonWinDock.Dock;
using LeonWinDock.Platform.Windows.Display;

namespace LeonWinDock.Shell;

/// <summary>
/// 主程序入口：装配 Dock 模块、运行窗口消息循环，窗口关闭后退出。
/// 本阶段只接入 Dock 原型：不隐藏任务栏、不修改系统设置、不请求管理员权限，
/// 也不包含 TopBar 与设置中心。
/// </summary>
internal static class Program
{
    private const int StartupFailureExitCode = 1;
    private const string LogCategory = "Shell";

    [STAThread]
    private static int Main(string[] args)
    {
        using var log = new FileLogSink(ReadOptionValue(args, "--log-file"));

        // 必须在创建任何窗口之前声明 DPI 感知，之后的窗口坐标才是真实的物理像素。
        var awareness = DpiAwareness.TryEnablePerMonitorV2();
        log.Write(LogLevel.Information, LogCategory, $"DPI 感知级别：{awareness}。");

        using var dock = new DockModule(
            new DockOptions { WindowTitle = "LeonWinDock Dock 原型（右键面板退出）" },
            log);

        dock.ItemInvoked += (_, e) => log.Write(LogLevel.Information, LogCategory, $"Dock 项目被点击：{e.Index}（{e.Item.Id}）。");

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

        dock.Show();
        return dock.RunMessageLoop();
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
