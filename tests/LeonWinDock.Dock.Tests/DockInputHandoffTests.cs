using LeonWinDock.Dock;
using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// 启动阶段输入路径切换时的语义：窗口消息回退先看到按下、内容区指针源接管后看到抬起，
/// 仍然是一次完整点击；重复的移动不会重复处理；离开与捕获丢失能取消待完成的点击。
/// 纯逻辑，不依赖窗口与桌面会话。
/// </summary>
public class DockInputHandoffTests
{
    private static DockPointerEvent At(DockPointerAction action, int index, DockPointerOrigin origin)
    {
        var bounds = DockInputHarness.Layout.ItemBounds(index);
        return DockPointerEvent.At(action, bounds.CenterX, bounds.CenterY, origin);
    }

    [Fact]
    public void MoveRepeatedAcrossPathsAtTheSamePositionIsProcessedOnce()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.Move, 3, DockPointerOrigin.WindowMessage)));
        var appliedAfterFirst = input.Applied.Count;

        // 切换瞬间同一次移动可能先经窗口消息、再经内容区到达：位置相同，不重复处理。
        Assert.False(input.Process(At(DockPointerAction.Move, 3, DockPointerOrigin.IslandPointerSource)));

        Assert.Equal(3, input.State.HoveredIndex);
        Assert.Equal(appliedAfterFirst, input.Applied.Count);
    }

    [Fact]
    public void PressOnFallbackThenReleaseThroughIslandInvokesOnce()
    {
        using var input = new DockInputHarness();

        // 按下时窗口消息还是唯一路径，抬起已经由内容区指针源送达。
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 4, DockPointerOrigin.WindowMessage)));
        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 4, DockPointerOrigin.IslandPointerSource)));

        Assert.Collection(input.Invoked, index => Assert.Equal(4, index));
        Assert.Equal(-1, input.State.PressedIndex);
    }

    [Fact]
    public void RightPressOnFallbackThenReleaseThroughIslandRequestsMenuOnce()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.RightPress, 4, DockPointerOrigin.WindowMessage)));
        Assert.True(input.Process(At(DockPointerAction.RightRelease, 4, DockPointerOrigin.IslandPointerSource)));

        Assert.Equal(1, input.ContextMenus);
        Assert.False(input.State.IsRightPressed);
    }

    [Fact]
    public void LeaveDuringHandoffCancelsPressAndLaterReleaseDoesNotInvoke()
    {
        using var input = new DockInputHarness();

        // 切换到内容区时鼠标已经离开：首个事件是离开，按下被取消，随后迟到的抬起不算点击。
        Assert.True(input.Process(At(DockPointerAction.Move, 4, DockPointerOrigin.WindowMessage)));
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 4, DockPointerOrigin.WindowMessage)));
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource)));
        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 4, DockPointerOrigin.IslandPointerSource)));

        Assert.Empty(input.Invoked);
        Assert.Equal(-1, input.State.PressedIndex);
        Assert.Equal(-1, input.State.HoveredIndex);
    }

    [Fact]
    public void CaptureLostThroughIslandAfterFallbackPressResetsEverything()
    {
        using var input = new DockInputHarness();

        Assert.True(input.Process(At(DockPointerAction.Move, 2, DockPointerOrigin.WindowMessage)));
        Assert.True(input.Process(At(DockPointerAction.LeftPress, 2, DockPointerOrigin.WindowMessage)));
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.CaptureLost, DockPointerOrigin.IslandPointerSource)));

        Assert.Equal(-1, input.State.PressedIndex);
        Assert.Equal(-1, input.State.HoveredIndex);
        Assert.False(input.State.IsDragging);

        Assert.True(input.Process(At(DockPointerAction.LeftRelease, 2, DockPointerOrigin.IslandPointerSource)));
        Assert.Empty(input.Invoked);
        Assert.Equal(1f, input.Applied.Last(entry => entry.Index == 2).ScaleX);
    }

    [Fact]
    public void FirstIslandEventBeingMoveEstablishesHoverWithoutEnter()
    {
        using var input = new DockInputHarness();

        // 内容区第一个事件就是移动：没有进入事件也能建立悬停。
        Assert.True(input.Process(At(DockPointerAction.Move, 6, DockPointerOrigin.IslandPointerSource)));

        Assert.Equal(6, input.State.HoveredIndex);
        Assert.Equal(1.3f, input.Applied.Last(entry => entry.Index == 6).ScaleX);
    }

    [Fact]
    public void RightPressThroughWindowMessagesIsReleasedAsRightThroughIsland()
    {
        // 回退期按下的右键，抬起由内容区指针源送达：按键归属必须共享，否则会被当成左键抬起。
        var buttons = new DockButtonTrackerHolder();
        WindowMessagePointerAdapter.ApplyButtonState(MouseMessageKind.RightButtonDown, buttons);

        var release = IslandPointerAdapter.Translate(
            PointerInputKind.Released,
            10f,
            10f,
            isLeftButtonPressed: false,
            isRightButtonPressed: false,
            ref buttons.Buttons);

        Assert.NotNull(release);
        Assert.Equal(DockPointerAction.RightRelease, release!.Value.Action);
        Assert.False(buttons.Buttons.RightDown);
        Assert.False(buttons.Buttons.LeftDown);
    }

    [Fact]
    public void LeftPressThroughWindowMessagesIsReleasedAsLeftThroughIsland()
    {
        var buttons = new DockButtonTrackerHolder();
        WindowMessagePointerAdapter.ApplyButtonState(MouseMessageKind.LeftButtonDown, buttons);

        var release = IslandPointerAdapter.Translate(
            PointerInputKind.Released,
            10f,
            10f,
            isLeftButtonPressed: false,
            isRightButtonPressed: false,
            ref buttons.Buttons);

        Assert.NotNull(release);
        Assert.Equal(DockPointerAction.LeftRelease, release!.Value.Action);
        Assert.False(buttons.Buttons.LeftDown);
    }

    [Fact]
    public void LeavingClearsSharedButtonStateSoLaterReleaseIsNotMistakenForRight()
    {
        var buttons = new DockButtonTrackerHolder();
        WindowMessagePointerAdapter.ApplyButtonState(MouseMessageKind.RightButtonDown, buttons);

        var leave = IslandPointerAdapter.Translate(
            PointerInputKind.Exited,
            0f,
            0f,
            isLeftButtonPressed: false,
            isRightButtonPressed: false,
            ref buttons.Buttons);

        Assert.NotNull(leave);
        Assert.Equal(DockPointerAction.Leave, leave!.Value.Action);
        Assert.False(buttons.Buttons.RightDown);

        // 离开时状态机已经复位；之后的一次左键按下/抬起必须仍是左键。
        var press = IslandPointerAdapter.Translate(
            PointerInputKind.Pressed,
            10f,
            10f,
            isLeftButtonPressed: true,
            isRightButtonPressed: false,
            ref buttons.Buttons);
        Assert.Equal(DockPointerAction.LeftPress, press!.Value.Action);

        var release = IslandPointerAdapter.Translate(
            PointerInputKind.Released,
            10f,
            10f,
            isLeftButtonPressed: false,
            isRightButtonPressed: false,
            ref buttons.Buttons);
        Assert.Equal(DockPointerAction.LeftRelease, release!.Value.Action);
    }
}
