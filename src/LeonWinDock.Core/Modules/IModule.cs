namespace LeonWinDock.Core.Modules;

/// <summary>
/// 可被宿主统一管理生命周期的模块契约。Dock、TopBar、Controls 均以此接入主程序。
/// </summary>
public interface IModule
{
    /// <summary>模块唯一名称，用于日志与诊断。</summary>
    string Name { get; }

    /// <summary>启动模块。实现方不得在此阻塞 UI 线程。</summary>
    Task StartAsync(CancellationToken cancellationToken);

    /// <summary>停止模块并释放资源。必须可重复调用。</summary>
    Task StopAsync(CancellationToken cancellationToken);
}
