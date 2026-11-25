using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// 交互状态机：悬停、按下、抬起、拖出与右键的语义，以及它发布的目标缩放。
/// 纯逻辑，不依赖窗口与桌面会话。
/// </summary>
public class DockInteractionStateTests
{
    private const float HoverScale = 1.3f;
    private const float PressScale = HoverScale * 0.9f;

    private static (DockInteractionState State, List<(int Index, bool Hovered, float Scale)> Hovered, List<int> Invoked) Create()
    {
        var state = new DockInteractionState(DockLayoutOptions.Default);
        var hovered = new List<(int, bool, float)>();
        var invoked = new List<int>();

        state.HoverChanged += (index, isHovered, scale) => hovered.Add((index, isHovered, scale));
        state.ItemInvoked += invoked.Add;

        return (state, hovered, invoked);
    }

    [Fact]
    public void HoverTargetsHoverScaleAndLeavingRestoresNormalSize()
    {
        var (state, hovered, invoked) = Create();

        state.MoveTo(2);

        Assert.Equal(2, state.HoveredIndex);
        Assert.Equal(DockItemState.Hovered, state.GetState(2));
        Assert.Equal(HoverScale, state.GetTargetScale(2));
        Assert.Equal(1f, state.GetTargetScale(3));
        Assert.Equal(new[] { (2, true, HoverScale) }, hovered.ToArray());
        Assert.Empty(invoked);

        state.MoveTo(-1);

        Assert.Equal(-1, state.HoveredIndex);
        Assert.Equal(1f, state.GetTargetScale(2));
        Assert.Equal(new[] { (2, true, HoverScale), (2, false, 1f) }, hovered.ToArray());
        Assert.Empty(invoked);
    }

    [Fact]
    public void MovingToAnotherItemRetargetsImmediately()
    {
        var (state, hovered, _) = Create();

        state.MoveTo(1);
        state.MoveTo(4);

        Assert.Equal(4, state.HoveredIndex);
        Assert.Equal(1f, state.GetTargetScale(1));
        Assert.Equal(HoverScale, state.GetTargetScale(4));
        Assert.Equal(
            new[] { (1, true, HoverScale), (1, false, 1f), (4, true, HoverScale) },
            hovered.ToArray());
    }

    [Fact]
    public void RepeatedMoveToSameItemPublishesNothing()
    {
        var (state, hovered, _) = Create();

        state.MoveTo(5);
        state.MoveTo(5);
        state.MoveTo(5);

        Assert.Single(hovered);
    }

    [Fact]
    public void ClickInvokesItemWhenPressAndReleaseLandOnIt()
    {
        var (state, hovered, invoked) = Create();

        state.MoveTo(3);
        state.Press(3);

        Assert.Equal(3, state.PressedIndex);
        Assert.Equal(DockItemState.Pressed, state.GetState(3));
        Assert.Equal(PressScale, state.GetTargetScale(3), 5);
        Assert.False(state.IsDragging);

        state.Release(3);

        Assert.Collection(invoked, index => Assert.Equal(3, index));
        Assert.Equal(-1, state.PressedIndex);
        Assert.Equal(DockItemState.Hovered, state.GetState(3));
        Assert.Equal(HoverScale, state.GetTargetScale(3));
        Assert.Equal(
            new[] { (3, true, HoverScale), (3, true, PressScale), (3, true, HoverScale) },
            hovered.ToArray());
    }

    [Fact]
    public void DraggingOutMarksThePressedItemAsDragging()
    {
        var (state, hovered, invoked) = Create();

        state.MoveTo(3);
        state.Press(3);
        state.MoveTo(5);

        Assert.True(state.IsDragging);
        Assert.Equal(DockItemState.Dragging, state.GetState(3));
        Assert.Equal(3, state.PressedIndex);
        Assert.Equal(5, state.HoveredIndex);
        Assert.Equal(1.3f * 0.9f, state.GetTargetScale(3), 5);

        // 拖动过程中经过的项目同样是悬停项，状态与已发布的目标缩放保持一致。
        Assert.Equal(HoverScale, state.GetTargetScale(5));
        Assert.Equal((5, true, HoverScale), hovered[^1]);
        Assert.Empty(invoked);
    }

    [Fact]
    public void ReturningToThePressedItemEndsDraggingAndReleaseInvokes()
    {
        var (state, _, invoked) = Create();

        state.MoveTo(3);
        state.Press(3);
        state.MoveTo(5);
        state.MoveTo(3);

        Assert.False(state.IsDragging);
        Assert.Equal(DockItemState.Pressed, state.GetState(3));

        state.Release(3);

        // 回到按下项后抬起：落点仍是按下项，算作一次完整点击。
        Assert.Collection(invoked, index => Assert.Equal(3, index));
        Assert.Equal(DockItemState.Hovered, state.GetState(3));
    }

    [Fact]
    public void ReleasingOnAnotherItemDoesNotInvoke()
    {
        var (state, hovered, invoked) = Create();

        state.MoveTo(3);
        state.Press(3);
        state.MoveTo(5);
        state.Release(5);

        Assert.Empty(invoked);
        Assert.Equal(-1, state.PressedIndex);
        Assert.False(state.IsDragging);
        Assert.Equal(1f, state.GetTargetScale(3));
        Assert.Equal(HoverScale, state.GetTargetScale(5));
        Assert.Contains((3, false, 1f), hovered.ToArray());
    }

    [Fact]
    public void ReleaseWithoutPressDoesNothing()
    {
        var (state, hovered, invoked) = Create();

        state.Release(2);

        Assert.Empty(invoked);
        Assert.Empty(hovered);
        Assert.Equal(-1, state.PressedIndex);
    }

    [Fact]
    public void ResetClearsHoverPressAndDrag()
    {
        var (state, _, invoked) = Create();

        state.MoveTo(6);
        state.Press(6);
        state.MoveTo(1);
        state.Reset();

        Assert.Equal(-1, state.HoveredIndex);
        Assert.Equal(-1, state.PressedIndex);
        Assert.False(state.IsDragging);
        Assert.Equal(1f, state.GetTargetScale(6));
        Assert.Equal(1f, state.GetTargetScale(1));

        state.Reset();
        Assert.Empty(invoked);
    }

    [Fact]
    public void ContextMenuIsRequestedOnlyWhileNothingIsPressed()
    {
        var (state, _, _) = Create();
        var requested = 0;
        state.ContextMenuRequested += () => requested++;

        state.RequestContextMenu();
        Assert.Equal(1, requested);

        state.Press(2);
        state.RequestContextMenu();
        Assert.Equal(1, requested);

        state.Release(2);
        state.RequestContextMenu();
        Assert.Equal(2, requested);
    }

    [Fact]
    public void ConstructorValidatesOptions()
    {
        Assert.Throws<ArgumentNullException>(() => new DockInteractionState(null!));
        Assert.Throws<ArgumentException>(() => new DockInteractionState(DockLayoutOptions.Default with { HoverScale = 0f }));
    }
}
