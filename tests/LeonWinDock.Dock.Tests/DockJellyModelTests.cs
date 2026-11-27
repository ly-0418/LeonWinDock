using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// Jelly 目标场：连续指针 X 到每个图标 ScaleX、ScaleY、Offset 的纯数学映射。
/// 不创建窗口、不依赖合成对象，也不依赖固定项目数量。
/// </summary>
public class DockJellyModelTests
{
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
    public void NeighborScalesUseEqualIncrementRatioAndYieldOutward()
    {
        var centerIndex = 4;
        var left = Model.EvaluateItem(centerIndex - 1, Layout.ItemBounds(centerIndex).CenterX);
        var right = Model.EvaluateItem(centerIndex + 1, Layout.ItemBounds(centerIndex).CenterX);

        // X/Y 使用同一权重和固定增量比：邻居也保持 1.30 比 1.35 的纵横增量关系。
        Assert.Equal(
            (left.ScaleY - 1f) / (left.ScaleX - 1f),
            (right.ScaleY - 1f) / (right.ScaleX - 1f),
            3);
        Assert.Equal(0.35f / 0.30f, (left.ScaleY - 1f) / (left.ScaleX - 1f), 3);

        // 邻居向波峰外侧让位：左邻向左，右邻向右。
        Assert.True(left.OffsetX < 0f);
        Assert.True(right.OffsetX > 0f);
        Assert.InRange(MathF.Abs(left.OffsetX), 0.1f, 6f);
        Assert.InRange(MathF.Abs(right.OffsetX), 0.1f, 6f);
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
    public void FirstItemAtCenterReachesFullPeakAndMayExtendPastRow()
    {
        var layout = DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8);
        var model = new DockJellyModel(layout);
        var targets = new DockJellyTarget[layout.ItemCount];
        model.Evaluate(layout.ItemBounds(0).CenterX, -1, targets);
        var first = targets[0];
        var halfWidth = layout.ItemSize * first.ScaleX / 2f;
        var left = layout.ItemBounds(0).CenterX + first.OffsetX - halfWidth;
        var right = layout.ItemBounds(0).CenterX + first.OffsetX + halfWidth;

        Assert.Equal(1.30f, first.ScaleX, 3);
        Assert.Equal(1.35f, first.ScaleY, 3);
        Assert.True(left < layout.RowLeft, "首项应允许越过条体内容左缘");
        Assert.True(left >= 0f, "首项仍必须留在窗口内");
        Assert.True(right <= layout.WindowWidth);
    }

    [Fact]
    public void LastItemAtCenterReachesFullPeakAndMayExtendPastRow()
    {
        var layout = DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8);
        var model = new DockJellyModel(layout);
        var targets = new DockJellyTarget[layout.ItemCount];
        model.Evaluate(layout.ItemBounds(layout.ItemCount - 1).CenterX, -1, targets);
        var last = targets[^1];
        var halfWidth = layout.ItemSize * last.ScaleX / 2f;
        var left = layout.ItemBounds(layout.ItemCount - 1).CenterX + last.OffsetX - halfWidth;
        var right = layout.ItemBounds(layout.ItemCount - 1).CenterX + last.OffsetX + halfWidth;

        Assert.Equal(1.30f, last.ScaleX, 3);
        Assert.Equal(1.35f, last.ScaleY, 3);
        Assert.True(right > layout.RowRight, "末项应允许越过条体内容右缘");
        Assert.True(right <= layout.WindowWidth, "末项仍必须留在窗口内");
        Assert.True(left >= 0f);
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
                Assert.InRange(target.ScaleX, 1f, 1.301f);
                Assert.InRange(target.ScaleY, 1f, 1.351f);
                Assert.InRange(target.OffsetX, -6.01f, 6.01f);
                Assert.InRange(target.OffsetY, -0.01f, 0.01f);
                Assert.InRange(target.Influence, 0f, 1f);
            }
        }
    }

    [Fact]
    public void AdjacentCentersStayOrderedWithOutwardOffsets()
    {
        for (var step = Layout.RowLeft; step <= Layout.RowRight; step += 1f)
        {
            var targets = Evaluate(step);
            for (var index = 0; index + 1 < targets.Length; index++)
            {
                var left = Layout.ItemBounds(index).CenterX + targets[index].OffsetX;
                var right = Layout.ItemBounds(index + 1).CenterX + targets[index + 1].OffsetX;

                Assert.True(right > left, $"项目 {index}/{index + 1} 在 x={step:0.##} 时中心顺序交叉");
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
            var layout = DockLayout.Arrange(DockInputHarness.TestOptions, count, 620f, 80f);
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
        var wide = new DockJellyModel(Layout, DockJellyParameters.Default with { InfluenceRadiusInPitches = 2.0f });
        var narrow = new DockJellyModel(Layout, DockJellyParameters.Default with { InfluenceRadiusInPitches = 1.2f });
        var pointer = Layout.ItemBounds(4).CenterX;

        var wideNeighbor = wide.EvaluateItem(5, pointer);
        var narrowNeighbor = narrow.EvaluateItem(5, pointer);

        Assert.True(wideNeighbor.Influence > narrowNeighbor.Influence);
        Assert.True(wideNeighbor.ScaleX > narrowNeighbor.ScaleX);
    }

    [Fact]
    public void DefaultParametersUseTheSelectedStandardWave()
    {
        Assert.Equal(1.6f, Model.Parameters.InfluenceRadiusInPitches);
        Assert.Equal(1.30f, Model.Parameters.CenterScaleX);
        Assert.Equal(1.35f, Model.Parameters.CenterScaleY);

        var neighbor = Model.EvaluateItem(5, Layout.ItemBounds(4).CenterX);
        Assert.InRange(neighbor.Influence, 0.45f, 0.47f);
        Assert.InRange(neighbor.ScaleX, 1.13f, 1.14f);
        Assert.InRange(neighbor.ScaleY, 1.15f, 1.17f);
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
