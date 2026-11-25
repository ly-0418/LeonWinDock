using LeonWinDock.Platform.Windows.Composition;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests;

/// <summary>
/// 缩放动画时间线：替换动画时用它推算当前显示值并写入新动画的起始关键帧。
/// 纯函数测试，不依赖合成对象与桌面会话。
/// </summary>
public class ScaleAnimationTimelineTests
{
    private const double Duration = 220;

    [Fact]
    public void EvaluateReturnsEndpointsAtBothEnds()
    {
        Assert.Equal(1f, ScaleAnimationTimeline.Evaluate(1f, 1.3f, 0, Duration));
        Assert.Equal(1.3f, ScaleAnimationTimeline.Evaluate(1f, 1.3f, Duration, Duration));
        Assert.Equal(1.3f, ScaleAnimationTimeline.Evaluate(1.3f, 1f, 0, Duration));
        Assert.Equal(1f, ScaleAnimationTimeline.Evaluate(1.3f, 1f, Duration, Duration));
    }

    [Fact]
    public void EvaluateClampsOutsideTheAnimationWindow()
    {
        Assert.Equal(1f, ScaleAnimationTimeline.Evaluate(1f, 1.3f, -50, Duration));
        Assert.Equal(1.3f, ScaleAnimationTimeline.Evaluate(1f, 1.3f, Duration + 500, Duration));
    }

    [Fact]
    public void EvaluateIsMonotonicBetweenEndpoints()
    {
        var previous = 0f;
        for (var elapsed = 0.0; elapsed <= Duration; elapsed += 2)
        {
            var value = ScaleAnimationTimeline.Evaluate(1f, 1.3f, elapsed, Duration);
            Assert.True(value >= previous, $"在 {elapsed:0.#} ms 时缩放倒退：{previous} -> {value}");
            Assert.InRange(value, 1f, 1.3f);
            previous = value;
        }

        Assert.Equal(1.3f, previous);
    }

    [Fact]
    public void EaseStartsAndEndsAtTheTimelineBounds()
    {
        Assert.Equal(0, ScaleAnimationTimeline.Ease(0));
        Assert.Equal(1, ScaleAnimationTimeline.Ease(1));
        Assert.Equal(0, ScaleAnimationTimeline.Ease(-1));
        Assert.Equal(1, ScaleAnimationTimeline.Ease(2));
    }

    [Fact]
    public void EaseIsMonotonicAndEasesOut()
    {
        var previous = 0.0;
        for (var progress = 0.0; progress <= 1.0; progress += 0.01)
        {
            var eased = ScaleAnimationTimeline.Ease(progress);
            Assert.True(eased >= previous - 1e-9, $"缓动在 {progress:0.##} 处倒退");
            Assert.True(eased >= progress - 1e-9, $"缓动曲线不是缓出：f({progress:0.##})={eased:0.####}");
            Assert.True(eased <= 1 + 1e-9);
            previous = eased;
        }
    }

    [Fact]
    public void HalfwayValueMatchesTheEaseOutShape()
    {
        // 曲线的缓出部分集中在开头，半程应当明显超过线性进度，但不会提前到达终点。
        var halfway = ScaleAnimationTimeline.Ease(0.5);
        Assert.InRange(halfway, 0.75, 0.98);
    }

    [Fact]
    public void ZeroDurationJumpsStraightToTheTarget()
    {
        Assert.Equal(1.3f, ScaleAnimationTimeline.Evaluate(1f, 1.3f, 0, 0));
        Assert.Equal(1f, ScaleAnimationTimeline.Evaluate(1.3f, 1f, 100, 0));
    }
}
