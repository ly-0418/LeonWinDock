using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// Jelly 目标场：连续指针 X 到每个图标 ScaleX、ScaleY、Offset 的纯数学映射。
/// 不创建窗口、不依赖合成对象，也不依赖固定项目数量。
/// </summary>
public class DockJellyModelTests
{
    private const float Epsilon = 1e-5f;
    private static readonly DockLayout Layout = DockInputHarness.Layout;
    private static readonly DockJellyModel Model = new(Layout);

    [Fact]
    public void DefaultEvaluationRestoresEveryIcon()
    {
        var targets = Evaluate(float.NaN);

        Assert.All(targets, target => Assert.True(target.IsDefault));
        Assert.All(targets, target => Assert.Equal(0f, target.Influence));
    }

    [Fact]
    public void PointerAtIconCenterMakesThatIconTheStrongest()
    {
        var index = 3;
        var targets = Evaluate(Layout.ItemBounds(index).CenterX);

        Assert.Equal(1f, targets[index].Influence);
        Assert.Equal(1.30f, targets[index].ScaleX, 3);
        Assert.Equal(1.35f, targets[index].ScaleY, 3);
        Assert.Equal(0f, targets[index].OffsetX, 3);

        for (var other = 0; other < targets.Length; other++)
        {
            if (other == index)
            {
                continue;
            }

            Assert.True(targets[other].ScaleX < targets[index].ScaleX);
            Assert.True(targets[other].ScaleY < targets[index].ScaleY);
        }
    }

    [Fact]
    public void InfluenceDecaysMonotonicallyWithDistance()
    {
        var centerX = Layout.ItemBounds(4).CenterX;
        var first = Model.EvaluateItem(5, centerX);
        var second = Model.EvaluateItem(6, centerX);
        var third = Model.EvaluateItem(7, centerX);

        Assert.True(first.Influence > second.Influence);
        Assert.True(second.Influence > third.Influence);
        Assert.True(first.ScaleX > second.ScaleX);
        Assert.True(second.ScaleX > third.ScaleX);
        Assert.True(MathF.Abs(first.OffsetX) > MathF.Abs(second.OffsetX));
        Assert.True(MathF.Abs(second.OffsetX) >= MathF.Abs(third.OffsetX));
    }

    [Fact]
    public void NeighborDeformationIsNonUniformAndPulledTowardPointer()
    {
        var centerIndex = 4;
        var left = Model.EvaluateItem(centerIndex - 1, Layout.ItemBounds(centerIndex).CenterX);
        var right = Model.EvaluateItem(centerIndex + 1, Layout.ItemBounds(centerIndex).CenterX);

        // 邻居横向放大明显强于纵向，并且朝中心方向位移。
        Assert.True(left.ScaleX - 1f > (left.ScaleY - 1f) * 2f);
        Assert.True(right.ScaleX - 1f > (right.ScaleY - 1f) * 2f);
        Assert.True(left.OffsetX > 0f);
        Assert.True(right.OffsetX < 0f);
        Assert.InRange(left.OffsetX, 1f, 5f);
        Assert.InRange(right.OffsetX, -5f, -1f);
    }

    [Fact]
    public void NeighborInfluenceIsSymmetricAroundThePointer()
    {
        var centerIndex = 4;
        var centerX = Layout.ItemBounds(centerIndex).CenterX;
        var left = Model.EvaluateItem(centerIndex - 1, centerX);
        var right = Model.EvaluateItem(centerIndex + 1, centerX);

        Assert.Equal(left.Influence, right.Influence, 5);
        Assert.Equal(left.ScaleX, right.ScaleX, 5);
        Assert.Equal(left.ScaleY, right.ScaleY, 5);
        Assert.Equal(left.OffsetX, -right.OffsetX, 5);
    }

    [Fact]
    public void CrossingAnIconBoundaryKeepsTargetsContinuous()
    {
        var pitch = Layout.ItemSize + Layout.ItemSpacing;
        var boundary = Layout.ItemBounds(3).CenterX + (pitch / 2f);
        var step = 0.05f;

        var before = Evaluate(boundary - step);
        var at = Evaluate(boundary);
        var after = Evaluate(boundary + step);

        for (var index = 0; index < before.Length; index++)
        {
            AssertClose(index, before[index], at[index]);
            AssertClose(index, at[index], after[index]);
        }
    }

    [Fact]
    public void TinyPointerMovementDoesNotCauseTargetJumps()
    {
        var centerIndex = 5;
        var centerX = Layout.ItemBounds(centerIndex).CenterX;
        var before = Evaluate(centerX - 0.1f);
        var after = Evaluate(centerX + 0.1f);

        for (var index = 0; index < before.Length; index++)
        {
            Assert.True(MathF.Abs(before[index].ScaleX - after[index].ScaleX) < 0.002f);
            Assert.True(MathF.Abs(before[index].ScaleY - after[index].ScaleY) < 0.002f);
            Assert.True(MathF.Abs(before[index].OffsetX - after[index].OffsetX) < 0.25f);
        }
    }

    [Fact]
    public void LeftEdgeNeverPushesTheIconOutsideTheHitRow()
    {
        var targets = Evaluate(Layout.RowLeft + 0.1f);
        var first = targets[0];
        var halfWidth = Layout.ItemSize * first.ScaleX / 2f;
        var left = Layout.ItemBounds(0).CenterX + first.OffsetX - halfWidth;

        Assert.True(left >= Layout.RowLeft - Epsilon);
        Assert.True(left <= Layout.RowRight);
    }

    [Fact]
    public void RightEdgeNeverPushesTheIconOutsideTheHitRow()
    {
        var targets = Evaluate(Layout.RowRight - 0.1f);
        var last = targets[^1];
        var halfWidth = Layout.ItemSize * last.ScaleX / 2f;
        var right = Layout.ItemBounds(Layout.ItemCount - 1).CenterX + last.OffsetX + halfWidth;

        Assert.True(right <= Layout.RowRight + Epsilon);
        Assert.True(right >= Layout.RowLeft);
    }

    [Fact]
    public void EdgeHoverDoesNotRequireMissingNeighbors()
    {
        var leftEdge = Evaluate(Layout.ItemBounds(0).CenterX);
        var rightEdge = Evaluate(Layout.ItemBounds(Layout.ItemCount - 1).CenterX);

        Assert.Equal(1.30f, leftEdge[0].ScaleX, 3);
        Assert.Equal(1.30f, rightEdge[^1].ScaleX, 3);
        Assert.All(leftEdge, target => Assert.True(float.IsFinite(target.ScaleX)));
        Assert.All(rightEdge, target => Assert.True(float.IsFinite(target.ScaleX)));
    }

    [Fact]
    public void ScalesAndOffsetsStayInsideConfiguredSafeRanges()
    {
        for (var step = -20f; step <= Layout.PanelWidth + 20f; step += 0.5f)
        {
            var targets = Evaluate(step);
            foreach (var target in targets)
            {
                Assert.InRange(target.ScaleX, 1f, 1.4f);
                Assert.InRange(target.ScaleY, 1f, 1.45f);
                Assert.InRange(target.OffsetX, -5f, 5f);
                Assert.InRange(target.OffsetY, -0.01f, 0.01f);
                Assert.InRange(target.Influence, 0f, 1f);
            }
        }
    }

    [Fact]
    public void NeighborScaledWidthsDoNotOverlap()
    {
        var pitch = Layout.ItemSize + Layout.ItemSpacing;
        for (var step = Layout.RowLeft; step <= Layout.RowRight; step += 1f)
        {
            var targets = Evaluate(step);
            for (var index = 0; index + 1 < targets.Length; index++)
            {
                var left = Layout.ItemBounds(index).CenterX + targets[index].OffsetX;
                var right = Layout.ItemBounds(index + 1).CenterX + targets[index + 1].OffsetX;
                var leftHalf = Layout.ItemSize * targets[index].ScaleX / 2f;
                var rightHalf = Layout.ItemSize * targets[index + 1].ScaleX / 2f;
                var gap = (right - rightHalf) - (left + leftHalf);

                Assert.True(gap >= 0.99f, $"项目 {index}/{index + 1} 在 x={step:0.##} 时重叠，gap={gap:0.###}");
            }
        }
    }

    [Fact]
    public void PressedIconShrinksRelativeToHoverButKeepsInfluence()
    {
        var centerX = Layout.ItemBounds(2).CenterX;
        var hover = Model.EvaluateItem(2, centerX);
        var pressed = Model.EvaluateItem(2, centerX, 2);

        Assert.Equal(hover.Influence, pressed.Influence, 5);
        Assert.True(pressed.ScaleX < hover.ScaleX);
        Assert.True(pressed.ScaleY < hover.ScaleY);
        Assert.InRange(pressed.ScaleX, 1.1f, 1.2f);
    }

    [Fact]
    public void SamePointerInputProducesTheSameTargets()
    {
        var first = Evaluate(309.25f);
        var second = Evaluate(309.25f);

        Assert.Equal(first, second);
    }

    [Fact]
    public void AllOutputsAreFiniteForExtremePointerPositions()
    {
        foreach (var x in new[] { -10000f, -1f, 0f, Layout.PanelWidth, 10000f })
        {
            var targets = Evaluate(x);
            Assert.All(targets, target =>
            {
                Assert.True(float.IsFinite(target.ScaleX));
                Assert.True(float.IsFinite(target.ScaleY));
                Assert.True(float.IsFinite(target.OffsetX));
                Assert.True(float.IsFinite(target.OffsetY));
                Assert.True(float.IsFinite(target.Influence));
            });
        }
    }

    [Fact]
    public void ModelDoesNotDependOnAFixedIconCount()
    {
        foreach (var count in new[] { 0, 1, 2, 5, 8, 12 })
        {
            var layout = DockLayout.Arrange(DockLayoutOptions.Default, count, 620f, 80f);
            var model = new DockJellyModel(layout);
            var targets = new DockJellyTarget[count];
            model.Evaluate(310f, -1, targets);

            Assert.Equal(count, targets.Length);
            if (count > 0)
            {
                Assert.Contains(targets, target => target.ScaleX > 1f);
            }
        }
    }

    [Fact]
    public void LargerSigmaSpreadsInfluenceFurther()
    {
        var wide = new DockJellyModel(Layout, DockJellyParameters.Default with { SigmaInPitches = 1.2f });
        var narrow = new DockJellyModel(Layout, DockJellyParameters.Default with { SigmaInPitches = 0.45f });
        var pointer = Layout.ItemBounds(4).CenterX;

        var wideNeighbor = wide.EvaluateItem(5, pointer);
        var narrowNeighbor = narrow.EvaluateItem(5, pointer);

        Assert.True(wideNeighbor.Influence > narrowNeighbor.Influence);
        Assert.True(wideNeighbor.ScaleX > narrowNeighbor.ScaleX);
    }

    private static DockJellyTarget[] Evaluate(float pointerX)
    {
        var targets = new DockJellyTarget[Layout.ItemCount];
        Model.Evaluate(pointerX, -1, targets);
        return targets;
    }

    private static void AssertClose(int index, DockJellyTarget expected, DockJellyTarget actual)
    {
        Assert.True(
            MathF.Abs(expected.ScaleX - actual.ScaleX) < 0.001f,
            $"index {index} ScaleX {expected.ScaleX} -> {actual.ScaleX}");
        Assert.True(
            MathF.Abs(expected.ScaleY - actual.ScaleY) < 0.001f,
            $"index {index} ScaleY {expected.ScaleY} -> {actual.ScaleY}");
        Assert.True(
            MathF.Abs(expected.OffsetX - actual.OffsetX) < 0.01f,
            $"index {index} OffsetX {expected.OffsetX} -> {actual.OffsetX}");
        Assert.True(
            MathF.Abs(expected.OffsetY - actual.OffsetY) < 0.01f,
            $"index {index} OffsetY {expected.OffsetY} -> {actual.OffsetY}");
    }
}
