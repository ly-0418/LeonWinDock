using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>Dock 布局计算：标准条体几何、不同面板尺寸与项目数量。纯逻辑，不依赖桌面会话。</summary>
public class DockLayoutTests
{
    [Fact]
    public void DefaultLayoutCentersEightItemsInPanel()
    {
        var layout = DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8);

        Assert.Equal(8, layout.ItemCount);
        Assert.Equal(48f, layout.ItemSize);
        Assert.Equal(6f, layout.ItemSpacing);

        // 8 × 48 + 7 × 6 = 426，左右各留 14。
        Assert.Equal(14f, layout.StartX);
        Assert.Equal(14.8f + 58f - 5f - 48f, layout.ItemTop, 3);
        Assert.Equal(454f, layout.PanelWidth);
        Assert.Equal(58f, layout.PanelHeight);
        Assert.Equal(14.8f, layout.PanelTop, 3);
        Assert.Equal(72.8f, layout.WindowHeight, 3);

        Assert.Equal(14f - 3f, layout.RowLeft);
        Assert.Equal(14f + 426f + 3f, layout.RowRight);
        Assert.Equal(14.8f, layout.RowTop, 3);
    }

    [Fact]
    public void EveryItemHasTheSameSizeAndFixedSpacing()
    {
        var layout = DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8);

        Assert.Equal(8, layout.Items.Count);
        for (var index = 0; index < layout.ItemCount; index++)
        {
            var bounds = layout.ItemBounds(index);

            Assert.Equal(48f, bounds.Width);
            Assert.Equal(48f, bounds.Height);
            Assert.Equal(bounds.Y, layout.ItemTop);
            Assert.Equal(14f + (index * 54f), bounds.X);

            if (index > 0)
            {
                var previous = layout.ItemBounds(index - 1);
                Assert.Equal(6f, bounds.X - (previous.X + previous.Width));
            }
        }
    }

    [Theory]
    [InlineData(400f)]
    [InlineData(454f)]
    [InlineData(620f)]
    [InlineData(1000f)]
    public void RowStaysCenteredAtDifferentPanelWidths(float panelWidth)
    {
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, panelWidth, 58f);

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
        // 可用宽度 300 − 28 = 272；8 个图标加 7 个 6 的间隙后，每个图标只剩 28.75。
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 300f, 58f);

        Assert.Equal(28.75f, layout.ItemSize, 3);
        Assert.Equal(6f, layout.ItemSpacing);
        Assert.Equal(14f, layout.StartX, 3);
        Assert.All(layout.Items, bounds => Assert.Equal(layout.ItemSize, bounds.Width));
    }

    [Fact]
    public void ShortPanelCapsItemSizeByHeight()
    {
        // 高度方向可用 50 − 5 − 5 = 40，图标被高度限制为 40，而不是宽度方向的 48。
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 454f, 50f);

        Assert.Equal(40f, layout.ItemSize);
        Assert.Equal(5f, layout.ItemTop);
        Assert.Equal(0f, layout.RowTop);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(12)]
    public void DifferentItemCountsProduceUniformRows(int itemCount)
    {
        var layout = DockLayout.ArrangeDockBar(DockLayoutOptions.Default, itemCount);

        Assert.Equal(itemCount, layout.ItemCount);
        Assert.All(layout.Items, bounds => Assert.Equal(layout.ItemSize, bounds.Width));
        Assert.Equal(
            (layout.PanelWidth - (itemCount * layout.ItemSize) - ((itemCount - 1) * layout.ItemSpacing)) / 2f,
            layout.StartX,
            3);
    }

    [Fact]
    public void PanelTooSmallForItemsThrows()
    {
        Assert.Throws<ArgumentException>(() => DockLayout.Arrange(DockLayoutOptions.Default, 8, 40f, 58f));
    }

    [Fact]
    public void EmptyRowHasNoHitArea()
    {
        var layout = DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 0);

        Assert.Equal(0, layout.ItemCount);
        Assert.Empty(layout.Items);
        Assert.Equal(28f, layout.PanelWidth);
        Assert.Equal(-1, layout.HitTest(14f, 40f));
    }

    [Fact]
    public void InvalidArgumentsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DockLayout.ArrangeDockBar(DockLayoutOptions.Default, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => DockLayout.Arrange(DockLayoutOptions.Default, 8, 0f, 58f));
        Assert.Throws<ArgumentNullException>(() => DockLayout.Arrange(null!, 8, 454f, 58f));
        Assert.Throws<ArgumentException>(
            () => DockLayout.Arrange(DockLayoutOptions.Default with { ItemSize = 0f }, 8, 454f, 58f));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8).ItemBounds(8));
    }
}
