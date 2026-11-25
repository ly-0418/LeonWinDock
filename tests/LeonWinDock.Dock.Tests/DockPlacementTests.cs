using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>窗口定位与 DPI 换算：面板落在工作区底部中央，不压住任务栏。纯逻辑，不依赖桌面会话。</summary>
public class DockPlacementTests
{
    // 与验证机主显示器一致：2560×1600 屏幕，工作区 2560×1540（底部 60 像素是任务栏），缩放 125%。
    private static readonly DockWorkArea PrimaryWorkArea = new(0, 0, 2560, 1540);

    [Fact]
    public void CentersHorizontallyAboveWorkAreaBottom()
    {
        var placement = DockPlacement.Compute(PrimaryWorkArea, 1.25f, 620f, 80f, 12f);

        Assert.Equal(775, placement.Width);
        Assert.Equal(100, placement.Height);
        Assert.Equal(892, placement.X);
        Assert.Equal(1540 - 15 - 100, placement.Y);
    }

    [Theory]
    [InlineData(1.0f, 620, 80, 970, 1448)]
    [InlineData(1.25f, 775, 100, 892, 1425)]
    [InlineData(1.5f, 930, 120, 815, 1402)]
    [InlineData(2.0f, 1240, 160, 660, 1356)]
    public void PlacementFollowsDpiScaleAndStaysInsideWorkArea(
        float scale,
        int expectedWidth,
        int expectedHeight,
        int expectedX,
        int expectedY)
    {
        var placement = DockPlacement.Compute(PrimaryWorkArea, scale, 620f, 80f, 12f);

        Assert.Equal(expectedWidth, placement.Width);
        Assert.Equal(expectedHeight, placement.Height);
        Assert.Equal(expectedX, placement.X);
        Assert.Equal(expectedY, placement.Y);

        // 水平居中误差不超过半个物理像素，底部与工作区底边保持 12 DIP 的间距。
        Assert.InRange(Math.Abs((PrimaryWorkArea.Width - placement.Width) / 2.0 - placement.X), 0.0, 1.0);
        Assert.Equal(DockPlacementMargin(scale), PrimaryWorkArea.Top + PrimaryWorkArea.Height - (placement.Y + placement.Height));
        Assert.True(placement.X >= PrimaryWorkArea.Left);
        Assert.True(placement.X + placement.Width <= PrimaryWorkArea.Left + PrimaryWorkArea.Width);
        Assert.True(placement.Y + placement.Height <= PrimaryWorkArea.Top + PrimaryWorkArea.Height);
    }

    [Fact]
    public void OffsetWorkAreaIsRespected()
    {
        var workArea = new DockWorkArea(1920, 40, 2560, 1400);

        var placement = DockPlacement.Compute(workArea, 1.0f, 620f, 80f, 12f);

        Assert.Equal(1920 + ((2560 - 620) / 2), placement.X);
        Assert.Equal(40 + 1400 - 12 - 80, placement.Y);
    }

    [Fact]
    public void WorkAreaTooSmallThrows()
    {
        Assert.Throws<ArgumentException>(() => DockPlacement.Compute(new DockWorkArea(0, 0, 600, 1540), 1f, 620f, 80f, 12f));
        Assert.Throws<ArgumentException>(() => DockPlacement.Compute(new DockWorkArea(0, 0, 2560, 80), 1f, 620f, 80f, 12f));
        Assert.Throws<ArgumentException>(() => DockPlacement.Compute(PrimaryWorkArea, 1f, 620f, 80f, -1f));
        Assert.Throws<ArgumentException>(() => DockPlacement.Compute(PrimaryWorkArea, 1f, 0f, 80f, 12f));
    }

    [Fact]
    public void DipScaleRoundsToNearestPixel()
    {
        Assert.Equal(775, DipScale.ToPixels(620f, 1.25f));
        Assert.Equal(15, DipScale.ToPixels(12f, 1.25f));
        Assert.Equal(620f, DipScale.ToDip(775f, 1.25f));
        Assert.Equal(620f, DipScale.ToDip(DipScale.ToPixels(620f, 1.5f), 1.5f), 2);
    }

    private static int DockPlacementMargin(float scale) => DipScale.ToPixels(12f, scale);
}
