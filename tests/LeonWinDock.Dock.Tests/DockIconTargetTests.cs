using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

public sealed class DockIconTargetTests
{
    [Theory]
    [InlineData(1.0f, 64)]
    [InlineData(1.25f, 96)]
    [InlineData(1.5f, 96)]
    [InlineData(2.0f, 128)]
    public void ResolvesProductionBuckets(float dpiScale, int expected)
    {
        Assert.Equal(expected, DockIconTarget.Resolve(48f, 1.3f, dpiScale));
    }

    [Fact]
    public void UsesNextBucketForNonBoundarySizes()
    {
        Assert.Equal(64, DockIconTarget.Resolve(50f, 1f, 1f));
        Assert.Equal(128, DockIconTarget.Resolve(120f, 1f, 1f));
        Assert.Equal(256, DockIconTarget.Resolve(300f, 1f, 1f));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    public void RejectsInvalidArrangedSize(float size)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DockIconTarget.Resolve(size, 1.3f, 1f));
    }
}
