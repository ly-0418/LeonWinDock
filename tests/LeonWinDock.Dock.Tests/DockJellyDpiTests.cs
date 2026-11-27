using LeonWinDock.Dock;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// 100%/125%/150% DPI 下的 Jelly 模型、布局、命中与物理像素换算。
/// 这些测试只使用纯 DIP 数学模型和像素换算，不需要真实桌面或修改系统缩放。
/// </summary>
public class DockJellyDpiTests
{
    private static DockLayout Layout { get; } =
        DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8);

    private static DockJellyModel Model { get; } = new(Layout);

    [Theory]
    [InlineData(1.0f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    public void SameDipPointerProducesTheSameJellyTargetAfterPixelRoundTrip(float scale)
    {
        var dipX = 200.7f;
        var dipY = Layout.ItemBounds(0).CenterY;
        var baseline = Model.EvaluateItem(3, dipX);
        var physicalX = DipScale.ToPixels(dipX, scale);
        var roundTripX = DipScale.ToDip(physicalX, scale);
        var actual = Model.EvaluateItem(3, roundTripX);

        Assert.True(MathF.Abs(baseline.ScaleX - actual.ScaleX) < 0.005f);
        Assert.True(MathF.Abs(baseline.ScaleY - actual.ScaleY) < 0.005f);
        Assert.True(MathF.Abs(baseline.OffsetX - actual.OffsetX) < 0.05f);

        // 指针 Y 不进入 Jelly 模型；命中行仍必须能在同一 DIP 位置命中。
        Assert.Equal(3, Layout.HitTest(roundTripX, dipY));
    }

    [Theory]
    [InlineData(1.0f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    public void LogicalLayoutStaysIdenticalAcrossDpiScales(float scale)
    {
        Assert.Equal(454f, Layout.PanelWidth);
        Assert.Equal(58f, Layout.PanelHeight);
        Assert.Equal(48f, Layout.ItemSize);
        Assert.Equal(6f, Layout.ItemSpacing);
        Assert.Equal(38f, Layout.ItemBounds(0).CenterX);
        Assert.Equal(416f, Layout.ItemBounds(7).CenterX);
        Assert.Equal(11f, Layout.RowLeft);
        Assert.Equal(443f, Layout.RowRight);
        Assert.Equal(14.8f, Layout.PanelTop, 3);
        Assert.Equal(72.8f, Layout.WindowHeight, 3);

        // 面板与命中行只按 DIP 布局；DPI 只影响显示时的物理像素换算，不能在布局内部二次缩放。
        Assert.Equal(DipScale.ToPixels(454f, scale), DipScale.ToPixels(Layout.PanelWidth, scale));
        Assert.Equal(DipScale.ToPixels(58f, scale), DipScale.ToPixels(Layout.PanelHeight, scale));
        Assert.Equal(DipScale.ToPixels(72.8f, scale), DipScale.ToPixels(Layout.WindowHeight, scale));
    }

    [Theory]
    [InlineData(1.0f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    public void WindowMessagePixelPointerMapsToTheSameLogicalTarget(float scale)
    {
        var center = Layout.ItemBounds(4);
        var physicalX = DipScale.ToPixels(center.CenterX, scale);
        var physicalY = DipScale.ToPixels(center.CenterY, scale);

        var translated = WindowMessagePointerAdapter.Translate(
            MouseMessageKind.Move,
            physicalX,
            physicalY,
            scale);
        var direct = Model.EvaluateItem(4, center.CenterX);
        var fromMessage = Model.EvaluateItem(4, translated.X);

        Assert.True(MathF.Abs(direct.ScaleX - fromMessage.ScaleX) < 0.005f);
        Assert.True(MathF.Abs(direct.ScaleY - fromMessage.ScaleY) < 0.005f);
        Assert.True(MathF.Abs(direct.OffsetX - fromMessage.OffsetX) < 0.05f);
        Assert.Equal(4, Layout.HitTest(translated.X, translated.Y));
    }

    [Theory]
    [InlineData(1.0f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    public void OffsetConvertsOnceToPhysicalPixels(float scale)
    {
        var x = Layout.ItemBounds(3).CenterX + 10f;
        var target = Model.EvaluateItem(3, x);
        var physicalOffset = DipScale.ToPixels(target.OffsetX, scale);
        var roundTrip = DipScale.ToDip(physicalOffset, scale);

        Assert.InRange(MathF.Abs(physicalOffset - target.OffsetX * scale), 0f, 1f);
        Assert.True(MathF.Abs(roundTrip - target.OffsetX) < 0.5f);
    }

    [Theory]
    [InlineData(1.0f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    public void ScaledEdgeItemsStayInsideTheWindowAndMayExceedTheRow(float scale)
    {
        var physicalWindowLeft = 0;
        var physicalWindowRight = DipScale.ToPixels(Layout.WindowWidth, scale);

        foreach (var pointerX in new[] { Layout.ItemBounds(0).CenterX, Layout.ItemBounds(7).CenterX })
        {
            var index = Layout.HitTest(pointerX, Layout.ItemBounds(0).CenterY);
            var target = Model.EvaluateItem(index, pointerX);
            var visible = Layout.GetVisibleBounds(index, target);
            var left = DipScale.ToPixels(visible.X, scale);
            var right = DipScale.ToPixels(visible.Right, scale);

            Assert.True(left >= physicalWindowLeft - 1);
            Assert.True(right <= physicalWindowRight + 1);

            // 首/末项不再被 RowLeft/RowRight 夹紧：中心峰值时允许越过内容边缘。
            if (index == 0)
            {
                Assert.True(left < DipScale.ToPixels(Layout.RowLeft, scale));
            }
            else if (index == Layout.ItemCount - 1)
            {
                Assert.True(right > DipScale.ToPixels(Layout.RowRight, scale));
            }
        }
    }

    [Theory]
    [InlineData(1.0f)]
    [InlineData(1.25f)]
    [InlineData(1.5f)]
    public void JellyModelRemainsFiniteAcrossTheWholePointerRange(float scale)
    {
        var y = Layout.ItemBounds(0).CenterY;
        for (var pointerX = Layout.RowLeft - 20f; pointerX <= Layout.RowRight + 20f; pointerX += 0.5f)
        {
            var physicalX = DipScale.ToPixels(pointerX, scale);
            var dipX = DipScale.ToDip(physicalX, scale);
            var hit = Layout.HitTest(dipX, y);
            var target = hit >= 0 ? Model.EvaluateItem(hit, dipX) : DockJellyTarget.Default;

            Assert.True(float.IsFinite(target.ScaleX));
            Assert.True(float.IsFinite(target.ScaleY));
            Assert.True(float.IsFinite(target.OffsetX));
            Assert.True(float.IsFinite(target.OffsetY));
            Assert.True(target.ScaleX >= 1f);
            Assert.True(target.ScaleY >= 1f);
        }
    }
}
