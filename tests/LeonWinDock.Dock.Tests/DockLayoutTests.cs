using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>Dock 布局计算：默认布局、不同面板尺寸与项目数量。纯逻辑，不依赖桌面会话。</summary>
public class DockLayoutTests
{
    [Fact]
    public void DefaultLayoutCentersEightItemsInPanel()
    {
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 620f, 80f);

        Assert.Equal(8, layout.ItemCount);
        Assert.Equal(48f, layout.ItemSize);
        Assert.Equal(16f, layout.ItemSpacing);

        // 8 × 48 + 7 × 16 = 496，左右各留 62。
        Assert.Equal(62f, layout.StartX);
        Assert.Equal(80f - 12f - 48f, layout.ItemTop);
        Assert.Equal(620f, layout.PanelWidth);
        Assert.Equal(80f, layout.PanelHeight);

        Assert.Equal(62f - 8f, layout.RowLeft);
        Assert.Equal(62f + 496f + 8f, layout.RowRight);
        Assert.Equal(20f - 12f, layout.RowTop);
    }

    [Fact]
    public void EveryItemHasTheSameSizeAndFixedSpacing()
    {
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 620f, 80f);

        Assert.Equal(8, layout.Items.Count);
        for (var index = 0; index < layout.ItemCount; index++)
        {
            var bounds = layout.ItemBounds(index);

            Assert.Equal(48f, bounds.Width);
            Assert.Equal(48f, bounds.Height);
            Assert.Equal(bounds.Y, layout.ItemTop);
            Assert.Equal(62f + (index * 64f), bounds.X);

            if (index > 0)
            {
                var previous = layout.ItemBounds(index - 1);
                Assert.Equal(16f, bounds.X - (previous.X + previous.Width));
            }
        }
    }

    [Theory]
    [InlineData(400f)]
    [InlineData(620f)]
    [InlineData(1000f)]
    public void RowStaysCenteredAtDifferentPanelWidths(float panelWidth)
    {
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, panelWidth, 80f);

        var contentWidth = (8f * layout.ItemSize) + (7f * layout.ItemSpacing);

        Assert.Equal(panelWidth, layout.PanelWidth);
        Assert.Equal((panelWidth - contentWidth) / 2f, layout.StartX, 3);
        Assert.True(layout.StartX >= 0f);
        Assert.True(layout.StartX + contentWidth <= panelWidth);
        Assert.Equal(layout.StartX + contentWidth + (layout.ItemSpacing / 2f), layout.RowRight, 3);
    }

    [Fact]
    public void NarrowPanelShrinksItemsButKeepsSpacing()
    {
        // 可用宽度 300 − 40 = 260；8 个图标加 7 个 16 的间隙后，每个图标只剩 18.5。
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 300f, 80f);

        Assert.Equal(18.5f, layout.ItemSize, 3);
        Assert.Equal(16f, layout.ItemSpacing);
        Assert.Equal(20f, layout.StartX, 3);
        Assert.All(layout.Items, bounds => Assert.Equal(layout.ItemSize, bounds.Width));
    }

    [Fact]
    public void ShortPanelCapsItemSizeByHeight()
    {
        // 高度方向可用 50 − 12 = 38，图标被高度限制为 38，而不是宽度方向的 48。
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 620f, 50f);

        Assert.Equal(38f, layout.ItemSize);
        Assert.Equal(0f, layout.ItemTop);
        Assert.Equal(0f, layout.RowTop);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(12)]
    public void DifferentItemCountsProduceUniformRows(int itemCount)
    {
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, itemCount, 620f, 80f);

        Assert.Equal(itemCount, layout.ItemCount);
        Assert.All(layout.Items, bounds => Assert.Equal(layout.ItemSize, bounds.Width));
        Assert.Equal(
            (620f - (itemCount * layout.ItemSize) - ((itemCount - 1) * layout.ItemSpacing)) / 2f,
            layout.StartX,
            3);
    }

    [Fact]
    public void PanelTooSmallForItemsThrows()
    {
        Assert.Throws<ArgumentException>(() => DockLayout.Arrange(DockLayoutOptions.Default, 8, 40f, 80f));
    }

    [Fact]
    public void EmptyRowHasNoHitArea()
    {
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 0, 620f, 80f);

        Assert.Equal(0, layout.ItemCount);
        Assert.Empty(layout.Items);
        Assert.Equal(-1, layout.HitTest(310f, 40f));
    }

    [Fact]
    public void InvalidArgumentsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DockLayout.Arrange(DockLayoutOptions.Default, -1, 620f, 80f));
        Assert.Throws<ArgumentOutOfRangeException>(() => DockLayout.Arrange(DockLayoutOptions.Default, 8, 0f, 80f));
        Assert.Throws<ArgumentNullException>(() => DockLayout.Arrange(null!, 8, 620f, 80f));
        Assert.Throws<ArgumentException>(
            () => DockLayout.Arrange(DockLayoutOptions.Default with { ItemSize = 0f }, 8, 620f, 80f));
        Assert.Throws<ArgumentOutOfRangeException>(() => DockLayout.Arrange(DockLayoutOptions.Default, 8, 620f, 80f).ItemBounds(8));
    }
}
