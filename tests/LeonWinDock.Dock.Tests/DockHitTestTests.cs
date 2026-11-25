using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>命中测试：鼠标位置（面板内 DIP）对应哪个 Dock 项目。纯逻辑，不依赖桌面会话。</summary>
public class DockHitTestTests
{
    private static DockLayout CreateDefault() => DockLayout.Arrange(DockLayoutOptions.Default, 8, 620f, 80f);

    [Fact]
    public void CenterOfEveryItemHitsThatItem()
    {
        var layout = CreateDefault();

        for (var index = 0; index < layout.ItemCount; index++)
        {
            var bounds = layout.ItemBounds(index);

            Assert.Equal(index, layout.HitTest(bounds.CenterX, bounds.CenterY));
        }
    }

    [Fact]
    public void EveryPointInsideAnItemHitsIt()
    {
        var layout = CreateDefault();

        for (var index = 0; index < layout.ItemCount; index++)
        {
            var bounds = layout.ItemBounds(index);

            Assert.Equal(index, layout.HitTest(bounds.X + 0.5f, bounds.Y + 0.5f));
            Assert.Equal(index, layout.HitTest(bounds.X + bounds.Width - 0.5f, bounds.Y + bounds.Height - 0.5f));
        }
    }

    [Fact]
    public void GapBetweenItemsGoesToTheNearerItem()
    {
        var layout = CreateDefault();

        for (var index = 0; index < layout.ItemCount - 1; index++)
        {
            var left = layout.ItemBounds(index);
            var right = layout.ItemBounds(index + 1);
            var middle = (left.X + left.Width + right.X) / 2f;

            // 间隙左右各一半归更近的项目，横向滑动时不会在间隙处丢失悬停。
            Assert.Equal(index, layout.HitTest(middle - 0.5f, left.CenterY));
            Assert.Equal(index + 1, layout.HitTest(middle + 0.5f, right.CenterY));
        }
    }

    [Fact]
    public void HoverHeadroomAboveItemsStillHits()
    {
        var layout = CreateDefault();

        var first = layout.ItemBounds(0);
        var third = layout.ItemBounds(2);

        Assert.Equal(0, layout.HitTest(first.CenterX, layout.RowTop + 0.5f));
        Assert.Equal(2, layout.HitTest(third.CenterX, layout.ItemTop - 6f));
        Assert.Equal(-1, layout.HitTest(first.CenterX, layout.RowTop - 0.5f));
    }

    [Fact]
    public void PointsOutsideTheRowHitNothing()
    {
        var layout = CreateDefault();

        // 面板左右内边距、面板下方内边距、面板之外，都不属于任何项目。
        Assert.Equal(-1, layout.HitTest(10f, 40f));
        Assert.Equal(-1, layout.HitTest(610f, 40f));
        Assert.Equal(-1, layout.HitTest(layout.ItemBounds(0).CenterX, layout.PanelHeight));
        Assert.Equal(-1, layout.HitTest(-1f, 40f));
        Assert.Equal(-1, layout.HitTest(310f, -1f));
    }

    [Fact]
    public void BottomInsetBelongsToTheItemAtThatColumn()
    {
        var layout = CreateDefault();

        // 命中区纵向覆盖到面板底边，图标下方 12 DIP 的内边距仍归属同一列的项目。
        Assert.Equal(4, layout.HitTest(layout.ItemBounds(4).CenterX, layout.PanelHeight - 0.5f));
    }

    [Fact]
    public void ShrunkenLayoutHitsCorrectly()
    {
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 300f, 80f);

        Assert.Equal(8, layout.ItemCount);
        for (var index = 0; index < layout.ItemCount; index++)
        {
            var bounds = layout.ItemBounds(index);

            Assert.Equal(index, layout.HitTest(bounds.CenterX, bounds.CenterY));
        }
    }

    [Fact]
    public void DifferentItemCountsHitEveryItem()
    {
        foreach (var itemCount in new[] { 1, 3, 6, 12 })
        {
            var layout = DockLayout.Arrange(DockLayoutOptions.Default, itemCount, 620f, 80f);

            for (var index = 0; index < itemCount; index++)
            {
                Assert.Equal(index, layout.HitTest(layout.ItemBounds(index).CenterX, layout.ItemBounds(index).CenterY));
            }
        }
    }
}
