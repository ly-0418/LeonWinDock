using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// 统一指针输入模型：所有输入来源换算成 <see cref="DockPointerEvent"/> 之后，
/// 由同一个控制器做命中测试、同一个状态机维护状态。覆盖首次进入、快速移动、离开前的陈旧移动、
/// 拖动、捕获丢失、右键顺序与窗口关闭后的事件。纯逻辑，不依赖窗口与桌面会话。
/// </summary>
public class DockPointerInputTests
{
    private const float HoverScale = 1.3f;

    private static DockPointerEvent At(DockPointerAction action, int index, DockPointerOrigin origin = DockPointerOrigin.Synthetic)
    {
        var bounds = DockInputHarness.Layout.ItemBounds(index);
        return DockPointerEvent.At(action, bounds.CenterX, bounds.CenterY, origin);
    }

    private static DockPointerEvent Hit(DockPointerAction action, int index)
    {
        // 直接驱动状态机时由测试代填命中下标；正常运行时这一步由交互控制器统一完成。
        return At(action, index) with { HitIndex = index };
    }

    private static DockPointerEvent OverPanelPadding(DockPointerAction action)
    {
        // 面板留白：左侧内边距区域，不属于任何图标。
        return DockPointerEvent.At(action, 4f, 4f, DockPointerOrigin.Synthetic);
    }

    [Fact]
    public void EventCarriesDipCoordinatesAndSource()
    {
        var positioned = DockPointerEvent.At(DockPointerAction.Move, 309f, 40f, DockPointerOrigin.IslandPointerSource);
        var positionless = DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.WindowMessage);

        Assert.Equal(DockPointerAction.Move, positioned.Action);
        Assert.Equal(309f, positioned.X);
        Assert.Equal(40f, positioned.Y);
        Assert.Equal(DockPointerOrigin.IslandPointerSource, positioned.Origin);
        Assert.True(positioned.HasPosition);
        Assert.Equal(-1, positioned.HitIndex);

        Assert.False(positionless.HasPosition);
        Assert.True(float.IsNaN(positionless.X));
        Assert.True(float.IsNaN(positionless.Y));
        Assert.Equal(DockPointerOrigin.WindowMessage, positionless.Origin);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => DockPointerEvent.At(DockPointerAction.Move, float.NaN, 0f, DockPointerOrigin.Synthetic));
    }

    [Fact]
    public void ControllerHitTestsDipCoordinatesAgainstTheLayout()
    {
        using var input = new DockInputHarness();

        // 图标中心按 DIP 命中对应项目；坐标与像素无关，来源不影响命中结果。
        for (var index = 0; index < DockInputHarness.Layout.ItemCount; index++)
        {
            var origin = index % 2 == 0 ? DockPointerOrigin.IslandPointerSource : DockPointerOrigin.WindowMessage;
            Assert.True(input.Process(At(DockPointerAction.Move, index, origin)));
            Assert.Equal(index, input.State.HoveredIndex);
        }

        Assert.True(input.Process(OverPanelPadding(DockPointerAction.Move)));
        Assert.Equal(-1, input.State.HoveredIndex);
        Assert.Empty(input.Invoked);
    }

    [Fact]
    public void StateMachineAcceptsEveryNormalizedAction()
    {
        var state = new DockInteractionState(DockLayoutOptions.Default);
        var invoked = new List<int>();
        var menus = 0;
        state.ItemInvoked += invoked.Add;
        state.ContextMenuRequested += () => menus++;

        state.Process(Hit(DockPointerAction.Enter, 2));
        Assert.Equal(2, state.HoveredIndex);

        state.Process(Hit(DockPointerAction.Move, 4));
        Assert.Equal(4, state.HoveredIndex);

        state.Process(Hit(DockPointerAction.LeftPress, 4));
        Assert.Equal(4, state.PressedIndex);

        state.Process(Hit(DockPointerAction.LeftRelease, 4));
        Assert.Collection(invoked, index => Assert.Equal(4, index));
        Assert.Equal(-1, state.PressedIndex);

        state.Process(Hit(DockPointerAction.RightPress, 4));
        Assert.True(state.IsRightPressed);

        state.Process(Hit(DockPointerAction.RightRelease, 4));
        Assert.False(state.IsRightPressed);
        Assert.Equal(1, menus);

        state.Process(Hit(DockPointerAction.RightPress, 4));
        state.Process(DockPointerEvent.WithoutPosition(DockPointerAction.CaptureLost, DockPointerOrigin.Synthetic));
        Assert.Equal(-1, state.HoveredIndex);
        Assert.False(state.IsRightPressed);
        Assert.Equal(1, menus);

        state.Process(Hit(DockPointerAction.Enter, 1));
        state.Process(DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.Synthetic));
        Assert.Equal(-1, state.HoveredIndex);
    }

    [Fact]
    public void EnterFollowedByMoveAtTheSamePositionIsProcessedOnce()
    {
        using var input = new DockInputHarness();

        // 内容区进入后紧随一个位置相同的首个移动：只处理一次。
        Assert.True(input.Process(At(DockPointerAction.Enter, 2)));
        Assert.False(input.Process(At(DockPointerAction.Move, 2)));

        Assert.Equal(2, input.State.HoveredIndex);
        Assert.Equal(HoverScale, input.Applied.Single(entry => entry.Index == 2).ScaleX);
        Assert.Contains(input.Applied, entry => entry.Index != 2 && entry.ScaleX > 1f);
    }

    [Fact]
    public void StaleMoveBeforeLeaveIsIgnoredAndLeaveClearsHover()
    {
        using var input = new DockInputHarness();

        // 实测顺序：离开前先收到一条位置与上一条相同的 PointerMoved，然后才是 PointerExited。
        Assert.True(input.Process(At(DockPointerAction.Move, 3)));
        Assert.False(input.Process(At(DockPointerAction.Move, 3)));
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource)));

        Assert.Equal(-1, input.State.HoveredIndex);
        Assert.Equal(-1, input.State.PressedIndex);
        Assert.Equal(1f, input.Applied.Last(entry => entry.Index == 3).ScaleX);
        Assert.All(input.Controller.CurrentTargets, target => Assert.True(target.IsDefault));
        Assert.Empty(input.Invoked);
    }

    [Fact]
    public void StaleMoveToAnotherItemBeforeLeaveIsClearedByLeave()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.Move, 3)));
        Assert.True(input.Process(At(DockPointerAction.Move, 5)));
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource)));

        // 最终所有项目恢复原始尺寸：每个项目最后一次发布的目标缩放都是 1。
        Assert.Equal(-1, input.State.HoveredIndex);
        foreach (var index in new[] { 3, 5 })
        {
            Assert.Equal(1f, input.Applied.Last(entry => entry.Index == index).ScaleX);
        }

        Assert.Empty(input.Invoked);
    }

    [Fact]
    public void MoveAfterLeaveAtTheSamePositionIsProcessedAgain()
    {
        using var input = new DockInputHarness();

        // 离开后再次回到同一位置是一次新的进入，不能被“重复移动”规则丢弃。
        Assert.True(input.Process(At(DockPointerAction.Move, 2)));
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource)));
        Assert.True(input.Process(At(DockPointerAction.Move, 2)));

        Assert.Equal(2, input.State.HoveredIndex);
    }

    [Fact]
    public void DuplicateClickInputInvokesOnce()
    {
        using var input = new DockInputHarness();

        // 同一次点击的按下与抬起各到达两遍。
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 4)));
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 4)));
        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 4)));
        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 4)));

        Assert.Collection(input.Invoked, index => Assert.Equal(4, index));
    }

    [Fact]
    public void SameClickFromTwoOriginsInvokesOnce()
    {
        using var input = new DockInputHarness();

        // 同一次点击分别经岛指针源与窗口消息到达：状态机只认一次完整的按下与抬起。
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 4, DockPointerOrigin.IslandPointerSource)));
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 4, DockPointerOrigin.WindowMessage)));
        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 4, DockPointerOrigin.IslandPointerSource)));
        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 4, DockPointerOrigin.WindowMessage)));

        Assert.Collection(input.Invoked, index => Assert.Equal(4, index));
    }

    [Fact]
    public void ReleaseWithoutPressDoesNotInvoke()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 4)));

        Assert.Empty(input.Invoked);
        Assert.Equal(-1, input.State.PressedIndex);
    }

    [Fact]
    public void DragToAnotherItemThenReleaseThereDoesNotInvoke()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.Move, 2)));
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 2)));
        Assert.True(input.Process(At(DockPointerAction.Move, 4)));
        Assert.True(input.State.IsDragging);
        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 4)));

        Assert.Empty(input.Invoked);
        Assert.Equal(-1, input.State.PressedIndex);
        Assert.False(input.State.IsDragging);
        Assert.Equal(4, input.State.HoveredIndex);
        Assert.Equal(DockItemState.Normal, input.State.GetState(2));
        Assert.True(input.Applied.Last(entry => entry.Index == 2).ScaleX < input.Applied.Last(entry => entry.Index == 4).ScaleX);
    }

    [Fact]
    public void DragOutOfThePanelThenReleaseThereDoesNotInvoke()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.Move, 2)));
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 2)));
        Assert.True(input.Process(OverPanelPadding(DockPointerAction.Move)));
        Assert.True(input.State.IsDragging);
        Assert.True(input.Process(OverPanelPadding(DockPointerAction.LeftRelease)));

        Assert.Empty(input.Invoked);
        Assert.Equal(-1, input.State.PressedIndex);
        Assert.False(input.State.IsDragging);
        Assert.Equal(-1, input.State.HoveredIndex);
    }

    [Fact]
    public void CaptureLostResetsPressDragAndHover()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.Move, 2)));
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 2)));
        Assert.True(input.Process(At(DockPointerAction.Move, 6)));
        Assert.True(input.State.IsDragging);

        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.CaptureLost, DockPointerOrigin.IslandPointerSource)));

        Assert.Equal(-1, input.State.PressedIndex);
        Assert.Equal(-1, input.State.HoveredIndex);
        Assert.False(input.State.IsDragging);

        // 捕获丢失之后迟到的抬起不能算作点击。
        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 6)));
        Assert.Empty(input.Invoked);
        Assert.Equal(1f, input.Applied.Last(entry => entry.Index == 2).ScaleX);
        Assert.Equal(1f, input.Applied.Last(entry => entry.Index == 6).ScaleX);
    }

    [Fact]
    public void RightClickRequestsMenuOnceOnRelease()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.Enter, 2)));
        Assert.True(input.Process(At(DockPointerAction.RightPress, 2)));
        Assert.Equal(2, input.State.HoveredIndex);
        Assert.True(input.Process(At(DockPointerAction.Move, 4)));
        Assert.True(input.Process(At(DockPointerAction.RightRelease, 4)));

        Assert.Equal(1, input.ContextMenus);
        Assert.Empty(input.Invoked);
        Assert.Equal(-1, input.State.PressedIndex);
        Assert.False(input.State.IsRightPressed);
    }

    [Fact]
    public void RightReleaseWithoutRightPressDoesNotRequestMenu()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.RightRelease, 2)));

        Assert.Equal(0, input.ContextMenus);
    }

    [Fact]
    public void LeftPressCancelsPendingRightClick()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.RightPress, 2)));
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 2)));
        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 2)));
        Assert.True(input.Process(At(DockPointerAction.RightRelease, 2)));

        Assert.Collection(input.Invoked, index => Assert.Equal(2, index));
        Assert.Equal(0, input.ContextMenus);
    }

    [Fact]
    public void CaptureLostCancelsPendingRightClick()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.RightPress, 2)));
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.CaptureLost, DockPointerOrigin.IslandPointerSource)));
        Assert.True(input.Process(At(DockPointerAction.RightRelease, 2)));

        Assert.Equal(0, input.ContextMenus);
    }

    [Fact]
    public void LeaveCancelsPendingRightClick()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.RightPress, 2)));
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource)));
        Assert.True(input.Process(At(DockPointerAction.RightRelease, 2)));

        Assert.Equal(0, input.ContextMenus);
    }

    [Fact]
    public void EventsAfterControllerDisposalAreIgnored()
    {
        var input = new DockInputHarness();
        Assert.True(input.Process(At(DockPointerAction.Move, 2)));
        var appliedBeforeClose = input.Applied.Count;

        // 窗口关闭：控制器先退订再复位，此后到达的任何指针事件都不再进入状态机。
        input.Controller.Dispose();
        var appliedAfterClose = input.Applied.Count;

        Assert.False(input.Process(At(DockPointerAction.LeftPress, 2)));
        Assert.False(input.Process(At(DockPointerAction.LeftRelease, 2)));
        Assert.False(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource)));
        Assert.False(input.Process(At(DockPointerAction.RightPress, 2)));

        Assert.Equal(appliedBeforeClose, appliedAfterClose);
        Assert.Equal(appliedAfterClose, input.Applied.Count);
        Assert.Equal(-1, input.State.PressedIndex);
        Assert.Equal(-1, input.State.HoveredIndex);
        Assert.Empty(input.Invoked);
        Assert.Equal(0, input.ContextMenus);
    }
}
