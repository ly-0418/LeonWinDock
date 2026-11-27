using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// Jelly 交互控制器：连续指针事件必须重定向整场目标、跨越边界连续、
/// 跨越图标时中心平滑接替、离开后全部回弹，且相同目标不重复启动动画。
/// </summary>
public class DockJellyControllerTests
{
    private static readonly DockLayout Layout = DockInputHarness.Layout;

    [Fact]
    public void MovingBetweenIconsRetargetsTheWholeFieldWithoutReset()
    {
        using var input = new DockInputHarness();
        var y = Layout.ItemBounds(0).CenterY;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, Layout.ItemBounds(3).CenterX, y)));
        var first = input.Controller.CurrentTargets.ToArray();
        Assert.Equal(1.30f, first[3].ScaleX, 3);
        Assert.True(first[2].ScaleX > 1.05f);
        Assert.True(first[4].ScaleX > 1.05f);

        Assert.True(input.Process(Pointer(DockPointerAction.Move, Layout.ItemBounds(4).CenterX, y)));
        var second = input.Controller.CurrentTargets.ToArray();
        Assert.InRange(second[4].ScaleX, 1.29f, 1.31f);
        Assert.InRange(second[3].ScaleX, 1.0f, 1.15f);
        Assert.True(second[3].ScaleX < first[3].ScaleX);
        Assert.True(second[2].ScaleX < first[2].ScaleX);

        // 新中心不是从基础尺寸重新开始，而是由连续作用场接替。
        Assert.True(second[4].Influence > 0.99f);
        Assert.Equal(-1, input.State.PressedIndex);
    }

    [Fact]
    public void CrossingTheBoundaryKeepsTargetsContinuousWhileHitIndexChanges()
    {
        using var input = new DockInputHarness();
        var y = Layout.ItemBounds(0).CenterY;
        var boundary = Layout.ItemBounds(3).CenterX + ((Layout.ItemSize + Layout.ItemSpacing) / 2f);

        Assert.True(input.Process(Pointer(DockPointerAction.Move, boundary - 0.1f, y)));
        var before = input.Controller.CurrentTargets.ToArray();
        Assert.Equal(3, input.State.HoveredIndex);

        Assert.True(input.Process(Pointer(DockPointerAction.Move, boundary + 0.1f, y)));
        var after = input.Controller.CurrentTargets.ToArray();
        Assert.Equal(4, input.State.HoveredIndex);

        for (var index = 0; index < before.Length; index++)
        {
            Assert.True(MathF.Abs(before[index].ScaleX - after[index].ScaleX) < 0.003f);
            Assert.True(MathF.Abs(before[index].ScaleY - after[index].ScaleY) < 0.003f);
            Assert.True(MathF.Abs(before[index].OffsetX - after[index].OffsetX) < 0.05f);
        }
    }

    [Fact]
    public void TinyPointerMovementWithinTheSameIconDoesNotJump()
    {
        using var input = new DockInputHarness();
        var center = Layout.ItemBounds(5).CenterX;
        var y = Layout.ItemBounds(0).CenterY;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, center - 0.5f, y)));
        var before = input.Controller.CurrentTargets[5];
        Assert.True(input.Process(Pointer(DockPointerAction.Move, center + 0.5f, y)));
        var after = input.Controller.CurrentTargets[5];

        Assert.True(MathF.Abs(before.ScaleX - after.ScaleX) < 0.002f);
        Assert.True(MathF.Abs(before.ScaleY - after.ScaleY) < 0.002f);
        Assert.True(MathF.Abs(before.OffsetX - after.OffsetX) < 0.2f);
    }

    [Fact]
    public void SamePointerTargetDoesNotRestartAnimations()
    {
        using var input = new DockInputHarness();
        var x = Layout.ItemBounds(6).CenterX;
        var y = Layout.ItemBounds(0).CenterY;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y)));
        var count = input.AppliedTargets.Count;
        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y + 2f)));
        Assert.Equal(count, input.AppliedTargets.Count);
    }

#if DEBUG
    [Fact]
    public void VerticalPointerJitterWithinSameTargetSkipsModelEvaluation()
    {
        using var input = new DockInputHarness();
        var x = Layout.ItemBounds(3).CenterX;
        var y = Layout.ItemBounds(0).CenterY;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y)));
        var modelCount = input.Controller.ModelEvaluationCount;
        var appliedCount = input.AppliedTargets.Count;

        for (var offset = 1f; offset <= 5f; offset += 1f)
        {
            Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y + offset)));
        }

        Assert.Equal(modelCount, input.Controller.ModelEvaluationCount);
        Assert.Equal(appliedCount, input.AppliedTargets.Count);
        Assert.Equal(5, input.Controller.VerticalOnlySkipCount);

        // 水平移动仍必须重新计算，不能被 Y 去重误过滤。
        Assert.True(input.Process(Pointer(DockPointerAction.Move, x + 0.5f, y)));
        Assert.True(input.Controller.ModelEvaluationCount > modelCount);
    }
#endif

    [Fact]
    public void PressedIconUsesASmallerTargetButKeepsTheField()
    {
        using var input = new DockInputHarness();
        var x = Layout.ItemBounds(2).CenterX;
        var y = Layout.ItemBounds(0).CenterY;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y)));
        var hover = input.Controller.CurrentTargets[2];
        Assert.True(input.Process(Pointer(DockPointerAction.LeftPress, x, y)));
        var pressed = input.Controller.CurrentTargets[2];

        Assert.Equal(hover.Influence, pressed.Influence, 5);
        Assert.True(pressed.ScaleX < hover.ScaleX);
        Assert.True(pressed.ScaleY < hover.ScaleY);
        Assert.InRange(pressed.ScaleX, 1.1f, 1.2f);
        Assert.Equal(2, input.State.PressedIndex);
    }

    [Fact]
    public void MovingDuringPressRetargetsBothThePressedIconAndTheNewNeighbors()
    {
        using var input = new DockInputHarness();
        var y = Layout.ItemBounds(0).CenterY;
        var pressX = Layout.ItemBounds(2).CenterX;
        var moveX = Layout.ItemBounds(5).CenterX;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, pressX, y)));
        Assert.True(input.Process(Pointer(DockPointerAction.LeftPress, pressX, y)));
        Assert.True(input.Process(Pointer(DockPointerAction.Move, moveX, y)));

        Assert.True(input.State.IsDragging);
        Assert.Equal(5, input.State.HoveredIndex);
        Assert.Equal(2, input.State.PressedIndex);
        Assert.InRange(input.Controller.CurrentTargets[2].ScaleX, 1.0f, 1.18f);
        Assert.True(input.Controller.CurrentTargets[5].ScaleX > 1.2f);
        Assert.True(input.Controller.CurrentTargets[4].OffsetX < 0f);
    }

    [Fact]
    public void LeaveAndCaptureLostRestoreEveryTargetToDefault()
    {
        using var input = new DockInputHarness();
        var x = Layout.ItemBounds(4).CenterX;
        var y = Layout.ItemBounds(0).CenterY;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y)));
        Assert.True(input.Controller.IsJellyActive);
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource)));

        Assert.False(input.Controller.IsJellyActive);
        Assert.Equal(-1, input.State.HoveredIndex);
        Assert.All(input.Controller.CurrentTargets, target => Assert.True(target.IsDefault));

        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y)));
        Assert.True(input.Controller.IsJellyActive);
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.CaptureLost, DockPointerOrigin.IslandPointerSource)));

        Assert.False(input.Controller.IsJellyActive);
        Assert.All(input.Controller.CurrentTargets, target => Assert.True(target.IsDefault));
    }

    [Fact]
    public void ReleaseAfterCaptureLostDoesNotReapplyHoverAtTheOldPosition()
    {
        using var input = new DockInputHarness();
        var x = Layout.ItemBounds(3).CenterX;
        var y = Layout.ItemBounds(0).CenterY;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y)));
        Assert.True(input.Process(Pointer(DockPointerAction.LeftPress, x, y)));
        Assert.True(input.Process(DockPointerEvent.WithoutPosition(DockPointerAction.CaptureLost, DockPointerOrigin.IslandPointerSource)));
        Assert.True(input.Process(Pointer(DockPointerAction.LeftRelease, x, y)));

        Assert.Equal(-1, input.State.HoveredIndex);
        Assert.False(input.Controller.IsJellyActive);
        Assert.All(input.Controller.CurrentTargets, target => Assert.True(target.IsDefault));
    }

    [Fact]
    public void ResetRestoresDefaultTargetsAndReprocessingStartsANewField()
    {
        using var input = new DockInputHarness();
        var x = Layout.ItemBounds(6).CenterX;
        var y = Layout.ItemBounds(0).CenterY;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y)));
        input.Controller.Reset();

        Assert.False(input.Controller.IsJellyActive);
        Assert.All(input.Controller.CurrentTargets, target => Assert.True(target.IsDefault));
        Assert.Equal(-1, input.State.HoveredIndex);

        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y)));
        Assert.True(input.Controller.IsJellyActive);
        Assert.InRange(input.Controller.CurrentTargets[6].ScaleX, 1.29f, 1.31f);
    }

    [Fact]
    public void PointerOutsideTheRowKeepsTheWaveButOutsideTheWindowClearsIt()
    {
        using var input = new DockInputHarness();
        var x = Layout.ItemBounds(4).CenterX;
        var y = Layout.ItemBounds(0).CenterY;

        Assert.True(input.Process(Pointer(DockPointerAction.Move, x, y)));
        Assert.True(input.Process(Pointer(DockPointerAction.Move, 5f, y)));

        // 条体左右内边距仍在窗口内：不要求命中项，波继续按光标 X 存在。
        Assert.Equal(-1, input.State.HoveredIndex);
        Assert.True(input.Controller.IsJellyActive);
        Assert.True(input.Controller.CurrentTargets[0].ScaleX > 1.05f);

        Assert.True(input.Process(Pointer(DockPointerAction.Move, -5f, y)));
        Assert.False(input.Controller.IsJellyActive);
        Assert.All(input.Controller.CurrentTargets, target => Assert.True(target.IsDefault));
    }

    private static DockPointerEvent Pointer(DockPointerAction action, float x, float y)
    {
        return DockPointerEvent.At(action, x, y, DockPointerOrigin.Synthetic);
    }
}
