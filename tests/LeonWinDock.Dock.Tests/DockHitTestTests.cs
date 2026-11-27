using LeonWinDock.Dock;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>命中测试：鼠标位置（面板内 DIP）对应哪个 Dock 项目。纯逻辑，不依赖桌面会话。</summary>
public class DockHitTestTests
{
    private static DockLayout CreateDefault() => DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8);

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

        Assert.Equal(0, layout.HitTest(first.CenterX, layout.RowTop + 0.5f));
        Assert.Equal(-1, layout.HitTest(first.CenterX, layout.RowTop - 0.5f));
        Assert.Equal(-1, layout.HitTest(first.CenterX, layout.PanelTop - 0.5f));
    }

    [Fact]
    public void TransparentHeaderAbovePanelNeverHits()
    {
        var layout = CreateDefault();

        Assert.True(layout.PanelTop > 0f);
        Assert.Equal(-1, layout.HitTest(layout.ItemBounds(0).CenterX, layout.PanelTop - 0.5f));
        Assert.Equal(-1, layout.HitTest(layout.ItemBounds(4).CenterX, 0.5f));
        Assert.Equal(-1, layout.HitTest(layout.ItemBounds(7).CenterX, layout.PanelTop - 0.5f));
    }

    [Fact]
    public void PointsOutsideTheRowHitNothing()
    {
        var layout = CreateDefault();

        // 面板左右内边距、面板下方内边距、面板之外，都不属于任何项目。
        Assert.Equal(-1, layout.HitTest(10f, 40f));
        Assert.Equal(-1, layout.HitTest(layout.PanelWidth - 4f, 40f));
        Assert.Equal(-1, layout.HitTest(layout.ItemBounds(0).CenterX, layout.PanelBottom));
        Assert.Equal(-1, layout.HitTest(-1f, 40f));
        Assert.Equal(-1, layout.HitTest(layout.PanelWidth / 2f, -1f));
    }

    [Fact]
    public void BottomInsetBelongsToTheItemAtThatColumn()
    {
        var layout = CreateDefault();

        // 命中区纵向覆盖到面板底边，图标下方 5 DIP 的内边距仍归属同一列的项目。
        Assert.Equal(4, layout.HitTest(layout.ItemBounds(4).CenterX, layout.PanelBottom - 0.5f));
    }

    [Fact]
    public void ShrunkenLayoutHitsCorrectly()
    {
        var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 300f, 58f);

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
            var layout = DockLayout.ArrangeDockBar(DockLayoutOptions.Default, itemCount);

            for (var index = 0; index < itemCount; index++)
            {
                Assert.Equal(index, layout.HitTest(layout.ItemBounds(index).CenterX, layout.ItemBounds(index).CenterY));
            }
        }
    }

    [Fact]
    public void VisibleHitUsesExpandedHeadroomAndNeighborHeads()
    {
        var layout = CreateDefault();
        var model = new DockJellyModel(layout);
        var targets = new DockJellyTarget[layout.ItemCount];
        var pointer = layout.ItemBounds(3).CenterX;
        model.Evaluate(pointer, -1, targets);

        // 中心项和它越过条体顶边的邻居都应在 headroom 中按可见矩形命中。
        var centerHead = layout.GetVisibleBounds(3, targets[3]);
        Assert.Equal(3, layout.HitTestVisible(centerHead.CenterX, centerHead.Y + 0.5f, targets));

        var leftHead = layout.GetVisibleBounds(2, targets[2]);
        Assert.True(leftHead.Y < layout.PanelTop);
        Assert.Equal(2, layout.HitTestVisible(leftHead.CenterX, leftHead.Y + 0.5f, targets));

        // 窗口顶部透明区域仍然不属于任何图标。
        Assert.Equal(-1, layout.HitTestVisible(layout.ItemBounds(3).CenterX, 0.5f, targets));
    }

    [Fact]
    public void VisibleEdgeItemCanBeHitOutsideTheBaseRow()
    {
        var layout = CreateDefault();
        var model = new DockJellyModel(layout);
        var targets = new DockJellyTarget[layout.ItemCount];
        model.Evaluate(layout.ItemBounds(0).CenterX, -1, targets);

        var first = layout.GetVisibleBounds(0, targets[0]);
        Assert.True(first.X < layout.RowLeft);
        Assert.True(first.Y < layout.PanelTop);

        Assert.Equal(0, layout.HitTestVisible(first.X + 0.5f, first.Y + 0.5f, targets));
    }

    [Fact]
    public void VisibleOverlapChoosesTheNearerVisibleCenter()
    {
        var layout = CreateDefault();
        var model = new DockJellyModel(layout);
        var targets = new DockJellyTarget[layout.ItemCount];
        model.Evaluate(227f, -1, targets);

        var left = layout.GetVisibleBounds(3, targets[3]);
        var right = layout.GetVisibleBounds(4, targets[4]);
        var y = MathF.Max(left.Y, right.Y) + 0.5f;

        Assert.Equal(3, layout.HitTestVisible(222.0f, y, targets));
        Assert.Equal(4, layout.HitTestVisible(228.5f, y, targets));
    }

    [Fact]
    public void VisibleHitFallsBackToBaseCellsInsideTheBar()
    {
        var layout = CreateDefault();
        var model = new DockJellyModel(layout);
        var targets = new DockJellyTarget[layout.ItemCount];
        model.Evaluate(layout.ItemBounds(4).CenterX, -1, targets);

        for (var index = 0; index < layout.ItemCount; index++)
        {
            var baseBounds = layout.ItemBounds(index);
            Assert.Equal(
                layout.HitTest(baseBounds.CenterX, layout.PanelBottom - 0.5f),
                layout.HitTestVisible(baseBounds.CenterX, layout.PanelBottom - 0.5f, targets));
        }
    }
}
