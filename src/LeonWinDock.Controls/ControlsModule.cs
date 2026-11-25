using LeonWinDock.Core.Modules;

namespace LeonWinDock.Controls;

/// <summary>系统控制组件（网络、蓝牙、音量、电池、亮度）的骨架。</summary>
public sealed class ControlsModule : IModule
{
    public string Name => "Controls";

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
