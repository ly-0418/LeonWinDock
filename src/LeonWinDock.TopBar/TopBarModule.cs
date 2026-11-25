using LeonWinDock.Core.Modules;

namespace LeonWinDock.TopBar;

/// <summary>顶部状态栏模块的骨架，后续承载系统状态与菜单。</summary>
public sealed class TopBarModule : IModule
{
    public string Name => "TopBar";

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
