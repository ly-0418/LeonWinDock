using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// 启动阶段输入路径状态机：窗口消息回退只在内容区输入被确认之前生效，
/// 首个内容区事件立即切换并停用回退，超时后回退继续作为唯一处理路径。
/// 纯逻辑，不创建窗口，不依赖桌面会话。
/// </summary>
public class DockInputRoutingStateTests
{
    private const double Timeout = 1000;

    [Fact]
    public void BeforeShowOnlyIslandEventsAreAccepted()
    {
        var state = new DockInputRoutingState();

        Assert.Equal(DockInputPhase.IslandOnly, state.Phase);
        Assert.False(state.IslandInputObserved);

        // 未显示窗口时不安装窗口消息回退；内容区事件可以正常到达并处理。
        Assert.False(state.OnIslandInput());
        Assert.True(state.IslandInputObserved);
        Assert.False(state.OnWindowShown());
    }

    [Fact]
    public void ShowArmsWindowMessageFallbackUntilIslandInputArrives()
    {
        var state = new DockInputRoutingState();

        Assert.True(state.OnWindowShown());
        Assert.Equal(DockInputPhase.StartupFallback, state.Phase);
        Assert.False(state.IslandInputObserved);

        // 回退阶段内再次显示不重复安装。
        Assert.False(state.OnWindowShown());
        Assert.Equal(DockInputPhase.StartupFallback, state.Phase);
    }

    [Fact]
    public void FirstIslandInputSwitchesPhaseAndDisarmsFallback()
    {
        var state = new DockInputRoutingState();
        state.OnWindowShown();

        Assert.True(state.OnIslandInput());
        Assert.Equal(DockInputPhase.IslandOnly, state.Phase);
        Assert.True(state.IslandInputObserved);

        // 第二个事件不再触发切换。
        Assert.False(state.OnIslandInput());
        Assert.Equal(DockInputPhase.IslandOnly, state.Phase);
    }

    [Fact]
    public void TimeoutMovesToFallbackHeldExactlyOnce()
    {
        var state = new DockInputRoutingState();
        state.OnWindowShown();

        Assert.False(state.EvaluateTimeout(999, Timeout));
        Assert.Equal(DockInputPhase.StartupFallback, state.Phase);

        Assert.True(state.EvaluateTimeout(1000, Timeout));
        Assert.Equal(DockInputPhase.FallbackHeld, state.Phase);

        // 超时只记录一次；之后的输入仍然由窗口消息处理。
        Assert.False(state.EvaluateTimeout(5000, Timeout));
        Assert.Equal(DockInputPhase.FallbackHeld, state.Phase);
    }

    [Fact]
    public void LateIslandInputEndsHeldFallback()
    {
        var state = new DockInputRoutingState();
        state.OnWindowShown();
        Assert.True(state.EvaluateTimeout(2000, Timeout));

        Assert.True(state.OnIslandInput());
        Assert.Equal(DockInputPhase.IslandOnly, state.Phase);
        Assert.True(state.IslandInputObserved);
    }

    [Fact]
    public void HidingDisarmsFallbackAndShowingRearmsIt()
    {
        var state = new DockInputRoutingState();
        Assert.True(state.OnWindowShown());

        Assert.True(state.OnWindowHidden());
        Assert.Equal(DockInputPhase.IslandOnly, state.Phase);
        Assert.False(state.IslandInputObserved);

        // 内容区输入尚未确认时，下一次显示重新启用回退。
        Assert.True(state.OnWindowShown());
        Assert.Equal(DockInputPhase.StartupFallback, state.Phase);
    }

    [Fact]
    public void HidingAfterIslandInputObservedDoesNotRearmFallback()
    {
        var state = new DockInputRoutingState();
        state.OnWindowShown();
        state.OnIslandInput();

        Assert.False(state.OnWindowHidden());
        Assert.False(state.OnWindowShown());
        Assert.Equal(DockInputPhase.IslandOnly, state.Phase);
    }

    [Fact]
    public void DiagnosticsPhaseReflectsTimeoutWithoutChangingState()
    {
        var state = new DockInputRoutingState();
        state.OnWindowShown();

        // 诊断读取不能推动状态迁移；真正迁移发生在拥有线程处理输入时。
        Assert.Equal(DockInputPhase.FallbackHeld, state.GetDisplayPhase(1500, Timeout));
        Assert.Equal(DockInputPhase.StartupFallback, state.Phase);
        Assert.True(state.EvaluateTimeout(1500, Timeout));
        Assert.Equal(DockInputPhase.FallbackHeld, state.Phase);
    }

    [Fact]
    public void TimeoutBeforeShowHasNoEffect()
    {
        var state = new DockInputRoutingState();

        Assert.False(state.EvaluateTimeout(5000, Timeout));
        Assert.Equal(DockInputPhase.IslandOnly, state.Phase);
    }
}
