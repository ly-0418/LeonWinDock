using LeonWinDock.Dock;
using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Dock.Tests;

/// <summary>
/// 输入适配器：真实输入（内容区指针源）与窗口消息注入两条路径，换算之后对同一个控制器产生相同语义。
/// 只验证纯函数换算规则，不创建窗口，不依赖桌面会话。
/// </summary>
public class DockPointerAdapterTests
{
    private const uint WmMouseMove = 0x0200;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmRButtonDown = 0x0204;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmMouseLeave = 0x02A3;
    private const float Scale = 1.5f;

    [Fact]
    public void BothAdaptersProduceTheSameLeftClickInteraction()
    {
        var bounds = DockInputHarness.Layout.ItemBounds(3);
        var (x, y) = (bounds.CenterX, bounds.CenterY);

        using var island = new DockInputHarness();
        var buttons = default(DockButtonTracker);
        foreach (var kind in new[] { PointerInputKind.Entered, PointerInputKind.Moved })
        {
            island.Process(IslandPointerAdapter.Translate(kind, x, y, false, false, ref buttons)!.Value);
        }

        island.Process(IslandPointerAdapter.Translate(PointerInputKind.Pressed, x, y, true, false, ref buttons)!.Value);
        island.Process(IslandPointerAdapter.Translate(PointerInputKind.Released, x, y, false, false, ref buttons)!.Value);
        island.Process(IslandPointerAdapter.Translate(PointerInputKind.Exited, x, y, false, false, ref buttons)!.Value);

        using var messages = new DockInputHarness();
        foreach (var message in new[] { WmMouseMove, WmMouseMove, WmLButtonDown, WmLButtonUp, WmMouseLeave })
        {
            messages.Process(FromMessage(message, x, y));
        }

        Assert.Collection(island.Invoked, index => Assert.Equal(3, index));
        Assert.Equal(island.Invoked, messages.Invoked);
        Assert.Equal(Normalize(island.Applied), Normalize(messages.Applied));
        Assert.Equal(0, island.ContextMenus);
        Assert.Equal(island.ContextMenus, messages.ContextMenus);
        Assert.Equal(-1, island.State.HoveredIndex);
        Assert.Equal(-1, messages.State.HoveredIndex);
    }

    [Fact]
    public void BothAdaptersProduceTheSameRightClickInteraction()
    {
        var bounds = DockInputHarness.Layout.ItemBounds(5);
        var (x, y) = (bounds.CenterX, bounds.CenterY);

        using var island = new DockInputHarness();
        var buttons = default(DockButtonTracker);
        island.Process(IslandPointerAdapter.Translate(PointerInputKind.Moved, x, y, false, false, ref buttons)!.Value);
        island.Process(IslandPointerAdapter.Translate(PointerInputKind.Pressed, x, y, false, true, ref buttons)!.Value);
        island.Process(IslandPointerAdapter.Translate(PointerInputKind.Released, x, y, false, false, ref buttons)!.Value);

        using var messages = new DockInputHarness();
        foreach (var message in new[] { WmMouseMove, WmRButtonDown, WmRButtonUp })
        {
            messages.Process(FromMessage(message, x, y));
        }

        Assert.Equal(1, island.ContextMenus);
        Assert.Equal(island.ContextMenus, messages.ContextMenus);
        Assert.Empty(island.Invoked);
        Assert.Empty(messages.Invoked);
        Assert.Equal(Normalize(island.Applied), Normalize(messages.Applied));
    }

    [Fact]
    public void IslandAdapterDistinguishesLeftAndRightButton()
    {
        var buttons = default(DockButtonTracker);

        var leftPress = IslandPointerAdapter.Translate(PointerInputKind.Pressed, 10f, 20f, true, false, ref buttons)!.Value;
        var leftRelease = IslandPointerAdapter.Translate(PointerInputKind.Released, 10f, 20f, false, false, ref buttons)!.Value;
        var rightPress = IslandPointerAdapter.Translate(PointerInputKind.Pressed, 10f, 20f, false, true, ref buttons)!.Value;
        var rightRelease = IslandPointerAdapter.Translate(PointerInputKind.Released, 10f, 20f, false, false, ref buttons)!.Value;

        Assert.Equal(DockPointerAction.LeftPress, leftPress.Action);
        Assert.Equal(DockPointerAction.LeftRelease, leftRelease.Action);
        Assert.Equal(DockPointerAction.RightPress, rightPress.Action);
        Assert.Equal(DockPointerAction.RightRelease, rightRelease.Action);
        Assert.False(buttons.LeftDown);
        Assert.False(buttons.RightDown);
    }

    [Fact]
    public void IslandAdapterReleasesBothButtonsInOrder()
    {
        var buttons = new DockButtonTracker { LeftDown = true, RightDown = true };

        // 事件显示右键已松开：这是右键抬起。
        var rightRelease = IslandPointerAdapter.Translate(PointerInputKind.Released, 0f, 0f, true, false, ref buttons)!.Value;
        Assert.Equal(DockPointerAction.RightRelease, rightRelease.Action);
        Assert.False(buttons.RightDown);
        Assert.True(buttons.LeftDown);

        var leftRelease = IslandPointerAdapter.Translate(PointerInputKind.Released, 0f, 0f, false, false, ref buttons)!.Value;
        Assert.Equal(DockPointerAction.LeftRelease, leftRelease.Action);
        Assert.False(buttons.LeftDown);
    }

    [Fact]
    public void IslandAdapterMapsExitedAndCaptureLostAndClearsButtons()
    {
        var buttons = new DockButtonTracker { LeftDown = true, RightDown = true };

        var exited = IslandPointerAdapter.Translate(PointerInputKind.Exited, 0f, 0f, false, false, ref buttons)!.Value;
        var captured = IslandPointerAdapter.Translate(PointerInputKind.CaptureLost, 0f, 0f, false, false, ref buttons)!.Value;

        Assert.Equal(DockPointerAction.Leave, exited.Action);
        Assert.False(exited.HasPosition);
        Assert.Equal(DockPointerAction.CaptureLost, captured.Action);
        Assert.False(captured.HasPosition);
        Assert.False(buttons.LeftDown);
        Assert.False(buttons.RightDown);
    }

    [Fact]
    public void IslandAdapterKeepsDipCoordinatesAndOrigin()
    {
        var buttons = default(DockButtonTracker);

        var entered = IslandPointerAdapter.Translate(PointerInputKind.Entered, 309.25f, 40.5f, false, false, ref buttons)!.Value;
        var moved = IslandPointerAdapter.Translate(PointerInputKind.Moved, 315f, 40.5f, false, false, ref buttons)!.Value;

        Assert.Equal(DockPointerAction.Enter, entered.Action);
        Assert.Equal((309.25f, 40.5f), (entered.X, entered.Y));
        Assert.Equal(DockPointerAction.Move, moved.Action);
        Assert.Equal((315f, 40.5f), (moved.X, moved.Y));
        Assert.Equal(DockPointerOrigin.IslandPointerSource, entered.Origin);
        Assert.Equal(DockPointerOrigin.IslandPointerSource, moved.Origin);
    }

    [Fact]
    public void WindowMessageAdapterConvertsClientPixelsToDip()
    {
        var moved = WindowMessagePointerAdapter.Translate(MouseMessageKind.Move, 464, 60, 1.25f);

        Assert.Equal(DockPointerAction.Move, moved.Action);
        Assert.Equal(464 / 1.25f, moved.X);
        Assert.Equal(60 / 1.25f, moved.Y);
        Assert.Equal(DockPointerOrigin.WindowMessage, moved.Origin);
    }

    [Fact]
    public void WindowMessageAdapterMapsEveryButtonMessage()
    {
        var expectations = new[]
        {
            (MouseMessageKind.LeftButtonDown, DockPointerAction.LeftPress),
            (MouseMessageKind.LeftButtonUp, DockPointerAction.LeftRelease),
            (MouseMessageKind.RightButtonDown, DockPointerAction.RightPress),
            (MouseMessageKind.RightButtonUp, DockPointerAction.RightRelease),
        };

        foreach (var (kind, action) in expectations)
        {
            var input = WindowMessagePointerAdapter.Translate(kind, 300, 50, 1f);
            Assert.Equal(action, input.Action);
            Assert.True(input.HasPosition);
            Assert.Equal(DockPointerOrigin.WindowMessage, input.Origin);
        }
    }

    [Fact]
    public void WindowMessageLeaveHasNoPosition()
    {
        var leave = WindowMessagePointerAdapter.Translate(MouseMessageKind.Leave, 0, 0, 1f);

        Assert.Equal(DockPointerAction.Leave, leave.Action);
        Assert.False(leave.HasPosition);
        Assert.Equal(DockPointerOrigin.WindowMessage, leave.Origin);
    }

    [Theory]
    [InlineData(0x0200u, (uint)MouseMessageKind.Move)]
    [InlineData(0x0201u, (uint)MouseMessageKind.LeftButtonDown)]
    [InlineData(0x0202u, (uint)MouseMessageKind.LeftButtonUp)]
    [InlineData(0x0204u, (uint)MouseMessageKind.RightButtonDown)]
    [InlineData(0x0205u, (uint)MouseMessageKind.RightButtonUp)]
    [InlineData(0x02A3u, (uint)MouseMessageKind.Leave)]
    public void WindowMessageDecoderRecognizesEveryMouseMessage(uint message, uint expectedKind)
    {
        // 适配器依赖平台层的解码：每一条鼠标消息都必须能被识别，否则该输入会被静默丢弃。
        var decoded = WindowMouseMessage.TryDecode(message, MakeParam(300, 50), out var kind, out var point);

        Assert.True(decoded);
        Assert.Equal((MouseMessageKind)expectedKind, kind);
        if (kind == MouseMessageKind.Leave)
        {
            Assert.Equal(0, point.X);
        }
        else
        {
            Assert.Equal((300, 50), (point.X, point.Y));
        }
    }

    private static DockPointerEvent FromMessage(uint message, float xDip, float yDip)
    {
        Assert.True(WindowMouseMessage.TryDecode(message, MakeParam((int)Math.Round(xDip * Scale), (int)Math.Round(yDip * Scale)), out var kind, out var point));
        return WindowMessagePointerAdapter.Translate(kind, point.X, point.Y, Scale);
    }

    private static nint MakeParam(int x, int y) => (nint)(((y & 0xFFFF) << 16) | (x & 0xFFFF));

    private static List<string> Normalize(List<(int Index, float ScaleX)> applied)
    {
        // 窗口消息路径的坐标经过像素取整，命中同一图标即可；这里只比较项目与目标缩放。
        return applied.ConvertAll(entry => $"{entry.Index}:{entry.ScaleX:0.000}");
    }
}
