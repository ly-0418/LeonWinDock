using LeonWinDock.Platform.Windows.Composition;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests;

/// <summary>
/// Jelly 时间线：ScaleX、ScaleY、OffsetX、OffsetY 必须用同一缓动进度推进，
/// 这样动画重定向时不会出现某个属性已经回弹、另一个属性仍在前进。
/// 纯函数测试，不依赖合成对象与桌面会话。
/// </summary>
public class JellyAnimationTimelineTests
{
    private const double Duration = 170;
    private static readonly JellyVisualState From = new(1.05f, 1.02f, -1.5f, 0.25f);
    private static readonly JellyVisualState To = new(1.3f, 1.35f, 4.5f, -0.75f);

    [Fact]
    public void EvaluateReturnsEndpointsAtBothEnds()
    {
        Assert.Equal(From, JellyAnimationTimeline.Evaluate(From, To, 0, Duration));
        Assert.Equal(To, JellyAnimationTimeline.Evaluate(From, To, Duration, Duration));
        Assert.Equal(To, JellyAnimationTimeline.Evaluate(From, To, Duration + 100, Duration));
        Assert.Equal(From, JellyAnimationTimeline.Evaluate(From, To, -50, Duration));
    }

    [Fact]
    public void ZeroDurationJumpsStraightToTheTarget()
    {
        Assert.Equal(To, JellyAnimationTimeline.Evaluate(From, To, 0, 0));
        Assert.Equal(To, JellyAnimationTimeline.Evaluate(From, To, 100, 0));
    }

    [Fact]
    public void AllPropertiesUseTheSameEasedProgress()
    {
        var halfway = JellyAnimationTimeline.Evaluate(From, To, Duration / 2, Duration);

        var scaleXProgress = (halfway.ScaleX - From.ScaleX) / (To.ScaleX - From.ScaleX);
        var scaleYProgress = (halfway.ScaleY - From.ScaleY) / (To.ScaleY - From.ScaleY);
        var offsetXProgress = (halfway.OffsetX - From.OffsetX) / (To.OffsetX - From.OffsetX);
        var offsetYProgress = (halfway.OffsetY - From.OffsetY) / (To.OffsetY - From.OffsetY);

        Assert.Equal(scaleXProgress, scaleYProgress, 5);
        Assert.Equal(scaleXProgress, offsetXProgress, 5);
        Assert.Equal(scaleXProgress, offsetYProgress, 5);
        Assert.InRange(scaleXProgress, 0.75f, 0.98f);
    }

    [Fact]
    public void EveryPropertyMovesMonotonicallyTowardTheTarget()
    {
        var previous = From;
        for (var elapsed = 0.0; elapsed <= Duration; elapsed += 2)
        {
            var current = JellyAnimationTimeline.Evaluate(From, To, elapsed, Duration);
            Assert.True(current.ScaleX >= previous.ScaleX);
            Assert.True(current.ScaleY >= previous.ScaleY);
            Assert.True(current.OffsetX >= previous.OffsetX);
            Assert.True(current.OffsetY <= previous.OffsetY);
            previous = current;
        }

        Assert.Equal(To, previous);
    }

    [Fact]
    public void ReversingTheTargetStartsFromTheGivenIntermediateState()
    {
        var halfway = JellyAnimationTimeline.Evaluate(From, To, Duration / 2, Duration);
        var reversed = JellyAnimationTimeline.Evaluate(halfway, From, 0, Duration);

        Assert.Equal(halfway, reversed);
        Assert.True(reversed.ScaleX > From.ScaleX);
        Assert.True(reversed.ScaleY > From.ScaleY);
    }

    [Fact]
    public void IdentityTargetReturnsIdentity()
    {
        var current = JellyAnimationTimeline.Evaluate(new JellyVisualState(1.2f, 1.1f, 3f, 0f), JellyVisualState.Identity, Duration, Duration);
        Assert.Equal(JellyVisualState.Identity, current);
    }
}
