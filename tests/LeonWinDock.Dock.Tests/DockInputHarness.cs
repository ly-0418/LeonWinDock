using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// 与 Dock 默认配置一致的布局与交互控制器，记录每次目标缩放、点击与右键菜单请求。
/// 纯逻辑，不创建窗口，不依赖桌面会话；供输入模型与输入适配器的测试共用。
/// </summary>
internal sealed class DockInputHarness : IDisposable
{
    /// <summary>
    /// 保留 64 DIP 中心距的测试布局，用于验证 Jelly 目标场与输入适配器的数学行为；
    /// 生产布局的紧凑几何由专门的布局/DPI 测试覆盖。
    /// </summary>
    internal static DockLayoutOptions TestOptions { get; } = DockLayoutOptions.Default with
    {
        ItemSpacing = 16f,
        HorizontalPadding = 20f,
        TopInset = 0f,
        BottomInset = 12f,
    };

    public static DockLayout Layout { get; } = DockLayout.Arrange(TestOptions, 8, 620f, 80f);

    public DockInteractionState State { get; } = new(DockLayoutOptions.Default);

    public List<(int Index, float ScaleX)> Applied { get; } = [];

    public List<(int Index, DockJellyTarget Target)> AppliedTargets { get; } = [];

    public List<int> Invoked { get; } = [];

    public int ContextMenus { get; private set; }

    public DockInteractionController Controller { get; }

    public DockInputHarness(DockJellyModel? jelly = null)
    {
        Controller = new DockInteractionController(
            Layout,
            State,
            new DockAnimationTiming(),
            (index, target, _) =>
            {
                Applied.Add((index, target.ScaleX));
                AppliedTargets.Add((index, target));
            },
            jelly);
        State.ItemInvoked += Invoked.Add;
        State.ContextMenuRequested += () => ContextMenus++;
    }

    public bool Process(in DockPointerEvent input) => Controller.Process(input);

    public void Dispose() => Controller.Dispose();
}
