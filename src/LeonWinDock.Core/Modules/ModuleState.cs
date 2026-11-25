namespace LeonWinDock.Core.Modules;

/// <summary>模块生命周期状态。</summary>
public enum ModuleState
{
    Created,
    Starting,
    Running,
    Stopping,
    Stopped,
    Failed,
}
