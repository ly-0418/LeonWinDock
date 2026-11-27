using System.Runtime.InteropServices;
using LeonWinDock.Dock;
using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Interop;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

/// <summary>
/// Dock 模块在真实窗口与 Composition 上的集成测试：窗口创建、显示、隐藏、销毁与资源释放。
/// 依赖桌面会话，沿用 <see cref="DesktopFactAttribute"/>；窗口不置顶，且不改动任务栏。
/// </summary>
[Trait("Category", "DesktopIntegration")]
public class DockIntegrationTests
{
    private static DockOptions TestOptions =>
        new() { WindowTitle = "LeonWinDock.Dock 集成测试（自动关闭）", TopMost = false };

    private static DockLayout TestLayout { get; } =
        DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8);

    private static DockModule StartVisibleDock()
    {
        var dock = new DockModule(TestOptions);
        dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        dock.Show();
        Assert.True(dock.GetDiagnostics().IsWindowVisible);
        return dock;
    }

    private static DockPointerEvent IslandMove(float x, float y)
        => DockPointerEvent.At(DockPointerAction.Move, x, y, DockPointerOrigin.IslandPointerSource);

    private static float RowY => TestLayout.ItemBounds(0).CenterY;

    [DesktopFact]
    public void CreatesWindowAndCompositionThenReleasesOnStop()
    {
        DesktopTestRunner.Run(() =>
        {
            var dock = new DockModule(TestOptions);
            try
            {
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();

                var running = dock.GetDiagnostics();
                Assert.True(dock.IsStarted);
                Assert.Equal(DockItemCatalog.CreatePlaceholders().Count, running.ItemCount);
                Assert.Equal(8, running.ItemCount);
                Assert.True(running.IsWindowCreated);
                Assert.True(running.IsCompositionAttached);
                Assert.False(running.IsWindowVisible);
                Assert.Equal(454f, running.PanelWidthDip);
                Assert.Equal(58f, running.PanelHeightDip);
                Assert.Equal(48f, running.ItemSizeDip);

                // 窗口包含条体上方的透明 hover 头部，因此高度大于可见条体。
                Assert.Equal(DipScale.ToPixels(TestLayout.WindowWidth, running.Scale), running.WindowWidth);
                Assert.Equal(DipScale.ToPixels(TestLayout.WindowHeight, running.Scale), running.WindowHeight);
                Assert.Equal(dock.OwnerThreadId, Environment.CurrentManagedThreadId);

                var handle = running.WindowHandle;
                Assert.NotEqual(0, handle);
                Assert.True(Native.IsWindow(handle));

                dock.Show();
                Assert.True(dock.GetDiagnostics().IsWindowVisible);

                dock.Hide();
                Assert.False(dock.GetDiagnostics().IsWindowVisible);

                // 拥有线程上没有消息循环在运行：停止会同步销毁窗口并完成清理。
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();

                var stopped = dock.GetDiagnostics();
                Assert.False(dock.IsStarted);
                Assert.False(stopped.IsWindowCreated);
                Assert.False(stopped.IsCompositionAttached);
                Assert.Equal(0, stopped.WindowHandle);
                Assert.False(Native.IsWindow(handle));
            }
            finally
            {
                dock.Dispose();
            }
        });
    }

    [DesktopFact]
    public void WindowRegionExcludesHeaderAndExpandsForHover()
    {
        DesktopTestRunner.Run(() =>
        {
            var dock = StartVisibleDock();
            try
            {
                var running = dock.GetDiagnostics();
                var baseBounds = ReadWindowRegionBounds(running.WindowHandle);
                var panelTopPixels = (int)MathF.Round(TestLayout.PanelTop * running.Scale);

                Assert.True(baseBounds.Top >= panelTopPixels - 1,
                    $"静止区域顶边 {baseBounds.Top} 应不低于条体顶边 {panelTopPixels}");
                Assert.InRange(baseBounds.Bottom, running.WindowHeight - 1, running.WindowHeight);

                var centerX = TestLayout.ItemBounds(3).CenterX;
                Assert.True(dock.InjectIslandPointerForTest(IslandMove(centerX, RowY)));
                Pump(20);
                var hoverBounds = ReadWindowRegionBounds(running.WindowHandle);

                Assert.True(hoverBounds.Top < baseBounds.Top - 8,
                    $"hover 区域顶边 {hoverBounds.Top} 应明显高于静止区域 {baseBounds.Top}");

                Assert.True(dock.InjectIslandPointerForTest(
                    DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource)));
                Pump(600);
                var restoredBounds = ReadWindowRegionBounds(running.WindowHandle);

                Assert.True(restoredBounds.Top >= panelTopPixels - 1,
                    $"指针离开后区域顶边 {restoredBounds.Top} 应回到条体顶边 {panelTopPixels}");
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Dispose();
            }
        });
    }

    private static NativeRect ReadWindowRegionBounds(nint handle)
    {
        var region = Native.CreateRectRgn(0, 0, 0, 0);
        try
        {
            var result = Native.GetWindowRgn(handle, region);
            Assert.NotEqual(0, result);
            Assert.NotEqual(1, result); // NULLREGION
            Assert.NotEqual(0, Native.GetRgnBox(region, out var bounds));
            return bounds;
        }
        finally
        {
            Native.DeleteObject(region);
        }
    }

    [DesktopFact]
    public void DockCanBeCreatedAgainInTheSameProcessAfterClose()
    {
        DesktopTestRunner.Run(() =>
        {
            // 同一线程上先后创建、关闭两次：验证窗口类、合成宿主与桥接在关闭后都能再次建立。
            var handles = new List<nint>();
            for (var round = 0; round < 2; round++)
            {
                var dock = new DockModule(TestOptions);
                try
                {
                    dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();

                    var diagnostics = dock.GetDiagnostics();
                    Assert.True(diagnostics.IsWindowCreated);
                    Assert.True(diagnostics.IsCompositionAttached);
                    Assert.NotEqual(0, diagnostics.WindowHandle);
                    Assert.DoesNotContain(diagnostics.WindowHandle, handles);
                    handles.Add(diagnostics.WindowHandle);

                    dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                    Assert.False(dock.GetDiagnostics().IsWindowCreated);
                }
                finally
                {
                    dock.Dispose();
                }
            }

            Assert.All(handles, handle => Assert.False(Native.IsWindow(handle)));
        });
    }

    [DesktopFact]
    public void FailedStartDoesNotLeaveTheModuleStarted()
    {
        DesktopTestRunner.Run(() =>
        {
            // 面板宽度远超任何显示器：定位阶段失败，模拟启动异常。
            var dock = new DockModule(new DockOptions { PanelWidthDip = 400_000f, TopMost = false });
            try
            {
                Assert.ThrowsAny<ArgumentException>(
                    () => dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult());

                Assert.False(dock.IsStarted);
                var diagnostics = dock.GetDiagnostics();
                Assert.False(diagnostics.IsWindowCreated);
                Assert.False(diagnostics.IsCompositionAttached);
                Assert.Equal(0, diagnostics.WindowHandle);

                // 启动失败后模块不应被标记为已启动：再次启动走的是同一条失败路径，而不是“已启动”。
                Assert.ThrowsAny<ArgumentException>(
                    () => dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult());
            }
            finally
            {
                dock.Dispose();
            }
        });
    }

    [DesktopFact]
    public void DockModuleJellyHoverDrivesVisibleDockAndDisablesStartupFallback()
    {
        DesktopTestRunner.Run(() =>
        {
            var dock = StartVisibleDock();
            try
            {
                var centerX = TestLayout.ItemBounds(3).CenterX;
                Assert.True(dock.InjectIslandPointerForTest(IslandMove(centerX, RowY)));

                var diagnostics = dock.GetDiagnostics();
                Assert.Equal(3, diagnostics.HoveredIndex);
                Assert.True(diagnostics.IslandInputObserved);
                Assert.False(diagnostics.IsWindowMessageFallbackActive);
                Assert.True(diagnostics.IsJellyActive);

                var center = diagnostics.JellyTargets[3];
                Assert.InRange(center.ScaleX, 1.29f, 1.31f);
                Assert.InRange(center.ScaleY, 1.34f, 1.36f);
                Assert.True(MathF.Abs(center.OffsetX) < 0.5f);
                Assert.True(MathF.Abs(center.OffsetY) < 0.1f);
                Assert.True(dock.IsItemJellyAnimatingForTest(3));
                Assert.True(dock.IsItemJellyAnimatingForTest(2));
                Assert.True(dock.IsItemJellyAnimatingForTest(4));
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Dispose();
            }
        });
    }

    [DesktopFact]
    public void DockModuleJellyNeighborDeformationStaysInsideCompactRow()
    {
        DesktopTestRunner.Run(() =>
        {
            var dock = StartVisibleDock();
            try
            {
                var centerX = TestLayout.ItemBounds(4).CenterX;
                Assert.True(dock.InjectIslandPointerForTest(IslandMove(centerX, RowY)));

                var targets = dock.GetDiagnostics().JellyTargets;
                Assert.True(targets[4].ScaleX > 1.2f);
                Assert.True(targets[3].ScaleX > 1f);
                Assert.True(targets[5].ScaleX > 1f);
                Assert.True(targets[3].OffsetX < -0.5f);
                Assert.True(targets[5].OffsetX > 0.5f);
                Assert.Equal(0f, targets[3].OffsetY);
                Assert.Equal(0f, targets[5].OffsetY);
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Dispose();
            }
        });
    }

    [DesktopFact]
    public void DockModuleJellyPointerSweepRemainsContinuousAcrossAllItems()
    {
        DesktopTestRunner.Run(() =>
        {
            var dock = StartVisibleDock();
            try
            {
                foreach (var index in Enumerable.Range(0, TestLayout.ItemCount))
                {
                    var centerX = TestLayout.ItemBounds(index).CenterX;
                    Assert.True(dock.InjectIslandPointerForTest(IslandMove(centerX, RowY)));

                    var diagnostics = dock.GetDiagnostics();
                    Assert.Equal(index, diagnostics.HoveredIndex);
                    Assert.True(diagnostics.IsJellyActive);
                    var target = diagnostics.JellyTargets[index];
                    Assert.True(float.IsFinite(target.ScaleX));
                    Assert.True(float.IsFinite(target.ScaleY));
                    Assert.True(float.IsFinite(target.OffsetX));
                    Assert.True(float.IsFinite(target.OffsetY));
                }
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Dispose();
            }
        });
    }

    [DesktopFact]
    public void DockModuleJellyReverseKeepsLatestTarget()
    {
        DesktopTestRunner.Run(() =>
        {
            var dock = StartVisibleDock();
            try
            {
                var x3 = TestLayout.ItemBounds(3).CenterX;
                var x4 = TestLayout.ItemBounds(4).CenterX;
                Assert.True(dock.InjectIslandPointerForTest(IslandMove(x3, RowY)));
                var target3 = dock.GetDiagnostics().JellyTargets[3];
                Assert.True(target3.ScaleX > 1.2f);

                Assert.True(dock.InjectIslandPointerForTest(IslandMove(x4, RowY)));
                var after4 = dock.GetDiagnostics().JellyTargets;
                Assert.True(after4[4].ScaleX > 1.2f);
                Assert.True(after4[3].ScaleX < target3.ScaleX);

                Assert.True(dock.InjectIslandPointerForTest(IslandMove(x3, RowY)));
                var after3 = dock.GetDiagnostics().JellyTargets;
                Assert.True(after3[3].ScaleX > 1.2f);
                Assert.Equal(3, dock.GetDiagnostics().HoveredIndex);
                Assert.True(dock.IsItemJellyAnimatingForTest(3));
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Dispose();
            }
        });
    }

    [DesktopFact]
    public void DockModuleJellyLeaveRestoresWholeField()
    {
        DesktopTestRunner.Run(() =>
        {
            var dock = StartVisibleDock();
            try
            {
                Assert.True(dock.InjectIslandPointerForTest(
                    IslandMove(TestLayout.ItemBounds(3).CenterX, RowY)));
                Assert.True(dock.InjectIslandPointerForTest(
                    DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.IslandPointerSource)));

                var diagnostics = dock.GetDiagnostics();
                Assert.Equal(-1, diagnostics.HoveredIndex);
                Assert.False(diagnostics.IsJellyActive);
                Assert.All(diagnostics.JellyTargets, target => Assert.True(target.IsDefault));
                Assert.True(dock.IsItemJellyAnimatingForTest(3));
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Dispose();
            }
        });
    }

    [DesktopFact]
    public void DockModuleJellyEdgeHoverStaysInsideLogicalRow()
    {
        DesktopTestRunner.Run(() =>
        {
            var dock = StartVisibleDock();
            try
            {
                var left = TestLayout.RowLeft + 0.5f;
                var right = TestLayout.RowRight - 0.5f;
                Assert.True(dock.InjectIslandPointerForTest(IslandMove(left, RowY)));
                Assert.Equal(0, dock.GetDiagnostics().HoveredIndex);

                Assert.True(dock.InjectIslandPointerForTest(IslandMove(right, RowY)));
                Assert.Equal(7, dock.GetDiagnostics().HoveredIndex);

                var targets = dock.GetDiagnostics().JellyTargets;
                Assert.All(targets, target =>
                {
                    Assert.True(float.IsFinite(target.ScaleX));
                    Assert.True(float.IsFinite(target.ScaleY));
                    Assert.True(float.IsFinite(target.OffsetX));
                    Assert.True(float.IsFinite(target.OffsetY));
                });
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Dispose();
            }
        });
    }

    [DesktopFact]
    public void DockModuleCloseReleasesVisibleJellyResources()
    {
        DesktopTestRunner.Run(() =>
        {
            var dock = StartVisibleDock();
            var handle = dock.GetDiagnostics().WindowHandle;
            try
            {
                Assert.True(dock.InjectIslandPointerForTest(
                    IslandMove(TestLayout.ItemBounds(5).CenterX, RowY)));
                Assert.True(dock.IsItemJellyAnimatingForTest(5));

                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                var stopped = dock.GetDiagnostics();
                Assert.False(dock.IsStarted);
                Assert.False(stopped.IsWindowCreated);
                Assert.False(stopped.IsCompositionAttached);
                Assert.False(stopped.IsPointerInputAttached);
                Assert.Equal(0, stopped.WindowHandle);
                Assert.Empty(stopped.JellyTargets);
                Assert.False(dock.IsItemJellyAnimatingForTest(5));
                Assert.False(dock.InjectIslandPointerForTest(
                    IslandMove(TestLayout.ItemBounds(5).CenterX, RowY)));
                Assert.False(Native.IsWindow(handle));
            }
            finally
            {
                dock.Dispose();
            }
        });
    }

    [DesktopFact]
    public void CompositionAcceptsAVisualNodeForEachLayoutItem()
    {
        DesktopTestRunner.Run(() =>
        {
            var layout = DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8);
            var panelWidth = layout.PanelWidth;
            var panelHeight = layout.PanelHeight;
            using var host = NativeWindowHost.Create(new WindowOptions
            {
                Width = (int)MathF.Ceiling(layout.WindowWidth),
                Height = (int)MathF.Ceiling(layout.WindowHeight),
            });
            using var composition = new CompositionHost();

            composition.Attach(host.Window.Handle);
            composition.Resize(layout.WindowWidth, layout.WindowHeight);

            var panel = composition.CreateRoundedRectangle(panelWidth, panelHeight, 26f, new RgbaColor(246, 246, 248, 184));
            panel.SetBounds(0f, layout.PanelTop, panelWidth, panelHeight);
            composition.Root.AddChild(panel);

            var items = new List<CompositionVisualNode>();
            try
            {
                for (var index = 0; index < layout.ItemCount; index++)
                {
                    var bounds = layout.ItemBounds(index);
                    var item = composition.CreateRoundedRectangle(
                        bounds.Width,
                        bounds.Height,
                        bounds.Width / 4f,
                        new RgbaColor(64, 120, 216, 255));
                    item.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                    composition.Root.AddChild(item);
                    items.Add(item);
                }

                Assert.Equal(1 + layout.ItemCount, composition.Root.ChildCount);

                composition.Root.RemoveChild(items[0]);
                Assert.Equal(layout.ItemCount, composition.Root.ChildCount);
            }
            finally
            {
                foreach (var item in items)
                {
                    item.Dispose();
                }

                panel.Dispose();
            }
        });
    }

    [DesktopFact]
    public void PointerSourceIsSubscribedBeforeTheWindowIsShown()
    {
        DesktopTestRunner.Run(() =>
        {
            // 首次指针事件丢失的根因：InputPointerSource.GetForIsland 惰性创建后，极短时间内到达的第一个事件不会送出。
            // 回归条件：Attach 返回时指针源必须已经创建并订阅，早于窗口显示与任何真实输入。
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 620, Height = 80 });
            var composition = new CompositionHost();
            try
            {
                Assert.False(composition.IsPointerInputAttached);

                composition.Attach(host.Window.Handle);

                Assert.True(composition.IsPointerInputAttached);
                host.Show();
                Assert.True(host.Window.IsVisible);
            }
            finally
            {
                composition.Dispose();
            }

            Assert.False(composition.IsPointerInputAttached);
        });
    }

    [DesktopFact]
    public void PostedWindowMessagesDriveInteractionOnlyWhenExplicitlyEnabled()
    {
        DesktopTestRunner.Run(() =>
        {
            // 窗口消息适配器只在显式要求时接入。窗口不显示：投递的消息不依赖鼠标位置，也不会混入真实鼠标输入。
            var invoked = new List<int>();
            var menus = 0;
            using var dock = new DockModule(TestOptions, null, DockInputMode.IslandPointerAndWindowMessages);
            dock.ItemInvoked += (_, e) => invoked.Add(e.Index);
            dock.ContextMenuRequested += (_, _) => menus++;

            dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
            try
            {
                var running = dock.GetDiagnostics();
                Assert.False(running.IsWindowVisible);
                Assert.True(running.IsPointerInputAttached);

                var layout = DockLayout.Arrange(DockLayoutOptions.Default, running.ItemCount, running.PanelWidthDip, running.PanelHeightDip);
                var click = layout.ItemBounds(3);
                var menu = layout.ItemBounds(5);

                Post(running.WindowHandle, Native.WmMouseMove, click, running.Scale);
                Post(running.WindowHandle, Native.WmMouseMove, click, running.Scale);
                Post(running.WindowHandle, Native.WmLButtonDown, click, running.Scale);
                Post(running.WindowHandle, Native.WmLButtonUp, click, running.Scale);
                Post(running.WindowHandle, Native.WmMouseMove, menu, running.Scale);
                Post(running.WindowHandle, Native.WmRButtonDown, menu, running.Scale);
                Post(running.WindowHandle, Native.WmRButtonUp, menu, running.Scale);
                Pump(300);

                Assert.Collection(invoked, index => Assert.Equal(3, index));
                Assert.Equal(1, menus);
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            }

            Assert.False(dock.GetDiagnostics().IsPointerInputAttached);
        });
    }

    [DesktopFact]
    public void PostedWindowMessagesAreIgnoredInTheDefaultInputMode()
    {
        DesktopTestRunner.Run(() =>
        {
            // 默认只接入内容区指针源：投递的窗口消息不会进入状态机，保证真实鼠标只走一条路径。
            var invoked = new List<int>();
            var menus = 0;
            using var dock = new DockModule(TestOptions);
            dock.ItemInvoked += (_, e) => invoked.Add(e.Index);
            dock.ContextMenuRequested += (_, _) => menus++;

            dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
            try
            {
                var running = dock.GetDiagnostics();
                Assert.True(running.IsPointerInputAttached);

                var layout = DockLayout.Arrange(DockLayoutOptions.Default, running.ItemCount, running.PanelWidthDip, running.PanelHeightDip);
                var click = layout.ItemBounds(3);

                Post(running.WindowHandle, Native.WmMouseMove, click, running.Scale);
                Post(running.WindowHandle, Native.WmLButtonDown, click, running.Scale);
                Post(running.WindowHandle, Native.WmLButtonUp, click, running.Scale);
                Post(running.WindowHandle, Native.WmRButtonDown, click, running.Scale);
                Post(running.WindowHandle, Native.WmRButtonUp, click, running.Scale);
                Pump(300);

                Assert.Empty(invoked);
                Assert.Equal(0, menus);
                Assert.Equal(-1, dock.GetDiagnostics().HoveredIndex);
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void ShowingTheDockArmsTheStartupInputFallback()
    {
        DesktopTestRunner.Run(() =>
        {
            // 窗口显示之前不安装任何窗口消息路径；显示后、首个内容区事件之前，临时回退必须处于安装状态。
            using var dock = new DockModule(TestOptions);
            dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
            try
            {
                var beforeShow = dock.GetDiagnostics();
                Assert.False(beforeShow.IsWindowVisible);
                Assert.False(beforeShow.IsWindowMessageFallbackActive);
                Assert.Equal(DockInputPhase.IslandOnly, beforeShow.InputPhase);
                Assert.False(beforeShow.IslandInputObserved);

                dock.Show();

                // 同一线程上紧接着读取：内容区事件还排在消息队列里，尚未改变阶段。
                var shown = dock.GetDiagnostics();
                Assert.True(shown.IsWindowVisible);
                Assert.True(shown.IsWindowMessageFallbackActive);
                Assert.Equal(DockInputPhase.StartupFallback, shown.InputPhase);
                Assert.False(shown.IslandInputObserved);

                dock.Hide();
                var hidden = dock.GetDiagnostics();
                Assert.False(hidden.IsWindowMessageFallbackActive);
                Assert.Equal(DockInputPhase.IslandOnly, hidden.InputPhase);
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void StartupFallbackHandlesWindowMessagesUntilIslandInputArrives()
    {
        DesktopTestRunner.Run(() =>
        {
            // 真实窗口 + 真实投递消息：验证回退安装、输入处理、首个内容区事件切换、切换后消息不再处理。
            // 直接构造协同器而不启动 DockModule，避免真实鼠标位置影响判定。
            using var host = NativeWindowHost.Create(new WindowOptions
            {
                Width = (int)MathF.Ceiling(TestLayout.WindowWidth),
                Height = (int)MathF.Ceiling(TestLayout.WindowHeight),
            });
            var layout = TestLayout;
            var state = new DockInteractionState(DockLayoutOptions.Default);
            var invoked = new List<int>();
            state.ItemInvoked += invoked.Add;
            var applied = new List<(int Index, DockJellyTarget Target)>();
            using var controller = new DockInteractionController(
                layout,
                state,
                new DockAnimationTiming(),
                (index, target, _) => applied.Add((index, target)));
            var scale = Native.GetDpiForWindow(host.Window.Handle) / 96f;
            using var coordinator = new DockInputCoordinator(controller, host.Window, scale, null);

            coordinator.OnWindowShown();
            Assert.True(coordinator.IsWindowFallbackActive);
            Assert.Equal(DockInputPhase.StartupFallback, coordinator.Phase);

            // 回退期间窗口消息就是唯一处理路径：移动、按下、抬起都要进入同一个状态机。
            var first = layout.ItemBounds(3);
            Post(host.Window.Handle, Native.WmMouseMove, first, scale);
            Post(host.Window.Handle, Native.WmLButtonDown, first, scale);
            Post(host.Window.Handle, Native.WmLButtonUp, first, scale);
            Pump(250);

            // 回退确实把投递的移动与点击送进了状态机；阶段仍是回退，说明没有被内容区事件提前接管。
            Assert.Equal(DockInputPhase.StartupFallback, coordinator.Phase);
            Assert.True(coordinator.IsWindowFallbackActive);
            Assert.Collection(invoked, index => Assert.Equal(3, index));

            // 内容区指针源送来首个事件：立即切换并停用窗口消息回退。
            var takeover = layout.ItemBounds(5);
            coordinator.HandleIslandInput(
                DockPointerEvent.At(DockPointerAction.Move, takeover.CenterX, takeover.CenterY, DockPointerOrigin.IslandPointerSource));

            Assert.Equal(DockInputPhase.IslandOnly, coordinator.Phase);
            Assert.False(coordinator.IsWindowFallbackActive);
            Assert.True(coordinator.IslandInputObserved);
            Assert.Equal(5, state.HoveredIndex);

            // 切换之后投递的窗口消息不再进入状态机。
            Post(host.Window.Handle, Native.WmMouseMove, layout.ItemBounds(2), scale);
            Post(host.Window.Handle, Native.WmLButtonDown, layout.ItemBounds(2), scale);
            Post(host.Window.Handle, Native.WmLButtonUp, layout.ItemBounds(2), scale);
            Pump(250);

            Assert.Equal(5, state.HoveredIndex);
            Assert.Collection(invoked, index => Assert.Equal(3, index));
        });
    }

    [DesktopFact]
    public void ScaleAnimationCanBeRetargetedRepeatedlyAndStopsCleanly()
    {
        DesktopTestRunner.Run(() =>
        {
            // 真正的合成对象上连续替换缩放动画：每次替换都必须保持“有一个动画在运行”，
            // 停止后动画状态归零，随后直接设置缩放不残留动画。
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 48, Height = 48 });
            using var composition = new CompositionHost();
            composition.Attach(host.Window.Handle);
            composition.Resize(48f, 48f);

            var node = composition.CreateRoundedRectangle(48f, 48f, 12f, new RgbaColor(64, 120, 216, 255));
            node.SetBounds(0f, 0f, 48f, 48f);
            composition.Root.AddChild(node);
            try
            {
                // 与 Dock 悬停进出相同的时长，在 1.0 与 1.3 之间交替替换 60 次。
                for (var i = 0; i < 60; i++)
                {
                    var target = i % 2 == 0 ? 1.3f : 1f;
                    var duration = i % 2 == 0 ? TimeSpan.FromMilliseconds(220) : TimeSpan.FromMilliseconds(180);
                    node.StartScaleAnimation(target, duration);
                    Assert.True(node.IsScaleAnimating);
                }

                // 相同目标重复启动、极短时长与直接设置缩放都要能正常收敛。
                node.StartScaleAnimation(1f, TimeSpan.FromMilliseconds(180));
                node.StartScaleAnimation(1.3f, TimeSpan.FromMilliseconds(1));
                Assert.True(node.IsScaleAnimating);

                node.StopScaleAnimation();
                Assert.False(node.IsScaleAnimating);

                node.SetScale(1.1f, 1.1f);
                Assert.False(node.IsScaleAnimating);
            }
            finally
            {
                node.Dispose();
            }
        });
    }

    [DesktopFact]
    public void JellyAnimationCanBeRetargetedRepeatedlyAndStopsCleanly()
    {
        DesktopTestRunner.Run(() =>
        {
            // 在真实合成对象上连续替换包含 Scale 与 Offset 的动画组：
            // 每次重定向都必须从当前视觉状态继续，停止后不残留动画组。
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 48, Height = 48 });
            using var composition = new CompositionHost();
            composition.Attach(host.Window.Handle);
            composition.Resize(48f, 48f);

            var node = composition.CreateRoundedRectangle(48f, 48f, 12f, new RgbaColor(64, 120, 216, 255));
            node.SetBounds(0f, 0f, 48f, 48f);
            node.SetCenterPoint(24f, 48f);
            composition.Root.AddChild(node);
            try
            {
                for (var i = 0; i < 80; i++)
                {
                    var scale = i % 2 == 0 ? 1.3f : 1f;
                    var offset = i % 2 == 0 ? 5f : 0f;
                    node.StartJellyAnimation(
                        scale,
                        i % 2 == 0 ? 1.35f : 1f,
                        offset,
                        0f,
                        TimeSpan.FromMilliseconds(i % 2 == 0 ? 170 : 140));
                    Assert.True(node.IsJellyAnimating);
                }

                node.StartJellyAnimation(1.12f, 1.06f, -2f, 0f, TimeSpan.FromMilliseconds(1));
                Assert.True(node.IsJellyAnimating);

                node.StopJellyAnimation();
                Assert.False(node.IsJellyAnimating);

                node.SetScale(1.1f, 1.1f);
                node.SetBounds(0f, 0f, 48f, 48f);
                Assert.False(node.IsJellyAnimating);
            }
            finally
            {
                node.Dispose();
            }
        });
    }

    [DesktopFact]
    public void JellyAnimationStopReusesResourcesAndDisposeIsIdempotent()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 48, Height = 48 });
            using var composition = new CompositionHost();
            composition.Attach(host.Window.Handle);
            composition.Resize(48f, 48f);

            var node = composition.CreateRoundedRectangle(48f, 48f, 12f, new RgbaColor(64, 120, 216, 255));
            node.SetBounds(0f, 0f, 48f, 48f);
            node.SetCenterPoint(24f, 48f);
            composition.Root.AddChild(node);

            node.StartJellyAnimation(1.3f, 1.35f, 4.5f, 0f, TimeSpan.FromMilliseconds(170));
            Assert.True(node.IsJellyAnimating);
            node.StopJellyAnimation();
            Assert.False(node.IsJellyAnimating);

            // 停止后同一个节点仍可重新创建完整动画组，随后 Dispose 必须可重复调用。
            node.StartJellyAnimation(1.1f, 1.05f, -2f, 0f, TimeSpan.FromMilliseconds(120));
            Assert.True(node.IsJellyAnimating);
            node.Dispose();
            Assert.False(node.IsJellyAnimating);
            node.Dispose();

            Assert.Throws<ObjectDisposedException>(() =>
                node.StartJellyAnimation(1f, 1f, 0f, 0f, TimeSpan.FromMilliseconds(100)));
        });
    }

    [DesktopFact]
    public void JellyHoverAffectsNeighborIconsInRealComposition()
    {
        DesktopTestRunner.Run(() =>
        {
            using var scene = new JellyVisualScene();
            Assert.True(scene.MoveToItem(3));
            var targets = scene.Targets;

            Assert.Equal(8, scene.Visuals.ItemCount);
            Assert.True(scene.Visuals.IsItemJellyAnimating(3));
            Assert.True(scene.Visuals.IsItemJellyAnimating(2));
            Assert.True(scene.Visuals.IsItemJellyAnimating(4));
            Assert.InRange(targets[3].ScaleX, 1.29f, 1.31f);
            Assert.InRange(targets[3].ScaleY, 1.34f, 1.36f);
            Assert.True(targets[2].ScaleX < targets[2].ScaleY);
            Assert.True(targets[4].ScaleX < targets[4].ScaleY);
            // 标准条体的中心距为 54 DIP，邻居按波坡向峰外让位。
            Assert.True(targets[2].OffsetX < -0.5f);
            Assert.True(targets[4].OffsetX > 0.5f);
        });
    }

    [DesktopFact]
    public void JellyMovementRetargetsContinuouslyInRealComposition()
    {
        DesktopTestRunner.Run(() =>
        {
            using var scene = new JellyVisualScene();
            Assert.True(scene.MoveToItem(3));
            var first = scene.Targets;

            Assert.True(scene.MoveToItem(4));
            var second = scene.Targets;

            Assert.InRange(second[4].ScaleX, 1.29f, 1.31f);
            Assert.InRange(second[3].ScaleX, 1.13f, 1.15f);
            Assert.True(second[3].ScaleX < first[3].ScaleX);
            Assert.True(scene.Visuals.IsItemJellyAnimating(3));
            Assert.True(scene.Visuals.IsItemJellyAnimating(4));

            // 快速在相邻图标间重定向：不重置控制器，也不清空整场作用。
            for (var i = 0; i < 120; i++)
            {
                Assert.True(scene.MoveToItem(i % 2 == 0 ? 3 : 4));
            }

            var rapid = scene.Targets;
            Assert.True(scene.Controller.IsJellyActive);
            Assert.True(rapid[3].Influence > 0.3f || rapid[4].Influence > 0.3f);
        });
    }

    [DesktopFact]
    public void JellyLeaveRestoresAllIconsInRealComposition()
    {
        DesktopTestRunner.Run(() =>
        {
            using var scene = new JellyVisualScene();
            Assert.True(scene.MoveToItem(4));
            Assert.True(scene.Controller.IsJellyActive);

            scene.Leave();

            Assert.False(scene.Controller.IsJellyActive);
            Assert.All(scene.Targets, target => Assert.True(target.IsDefault));
            Assert.True(scene.Visuals.IsItemJellyAnimating(4));
        });
    }

    [DesktopFact]
    public void JellyEdgeHoverDoesNotClipInRealComposition()
    {
        DesktopTestRunner.Run(() =>
        {
            using var scene = new JellyVisualScene();
            var layout = scene.Layout;

            Assert.True(scene.MoveToX(layout.ItemBounds(0).CenterX));
            var left = scene.Targets;
            var leftVisualEdge = layout.ItemBounds(0).CenterX + left[0].OffsetX
                - (layout.ItemSize * left[0].ScaleX / 2f);
            Assert.True(leftVisualEdge < layout.RowLeft);
            Assert.True(leftVisualEdge >= 0f);

            Assert.True(scene.MoveToX(layout.ItemBounds(layout.ItemCount - 1).CenterX));
            var right = scene.Targets;
            var rightVisualEdge = layout.ItemBounds(7).CenterX + right[7].OffsetX
                + (layout.ItemSize * right[7].ScaleX / 2f);
            Assert.True(rightVisualEdge > layout.RowRight);
            Assert.True(rightVisualEdge <= layout.WindowWidth);

            // 首/末项不再夹到约 1.104×；光标在项目中心时仍保持完整 1.30×/1.35× 峰值，
            // 允许图标越过条体内容边缘，但仍由窗口边界防御和峰值 region 保证不被裁切。
            Assert.InRange(left[0].ScaleX, 1.29f, 1.31f);
            Assert.InRange(right[7].ScaleX, 1.29f, 1.31f);
        });
    }

    [DesktopFact]
    public void JellyRapidPointerMovementRemainsStableAndReleases()
    {
        DesktopTestRunner.Run(() =>
        {
            using var scene = new JellyVisualScene();
            var layout = scene.Layout;
            var y = layout.ItemBounds(0).CenterY;

            for (var i = 0; i < 300; i++)
            {
                var x = layout.RowLeft + ((layout.RowRight - layout.RowLeft) * (i % 29) / 29f);
                Assert.True(scene.MoveToX(x, y));
            }

            Assert.True(scene.Controller.IsJellyActive);
            scene.Leave();
            Assert.False(scene.Controller.IsJellyActive);
            Assert.All(scene.Targets, target => Assert.True(target.IsDefault));

            // 释放后再创建一次，验证真实合成视觉树的创建/释放路径可重复。
            scene.Dispose();
            using var second = new JellyVisualScene();
            Assert.True(second.MoveToItem(5));
            Assert.True(second.Visuals.IsItemJellyAnimating(5));
        });
    }

    private sealed class JellyVisualScene : IDisposable
    {
        private readonly NativeWindowHost _host;
        private readonly CompositionHost _composition;
        private bool _disposed;

        public JellyVisualScene()
        {
            Layout = DockLayout.ArrangeDockBar(DockLayoutOptions.Default, 8);
            _host = NativeWindowHost.Create(new WindowOptions
            {
                Width = (int)MathF.Ceiling(Layout.WindowWidth),
                Height = (int)MathF.Ceiling(Layout.WindowHeight),
            });
            _composition = new CompositionHost();
            _composition.Attach(_host.Window.Handle);
            _composition.Resize(Layout.WindowWidth, Layout.WindowHeight);
            Visuals = DockVisualTree.Create(_composition, Layout, DockTheme.Default, 26f);
            State = new DockInteractionState(DockLayoutOptions.Default);
            Controller = new DockInteractionController(
                Layout,
                State,
                new DockAnimationTiming(),
                Visuals.SetItemJellyTarget);
        }

        public DockLayout Layout { get; }

        public DockVisualTree Visuals { get; }

        public DockInteractionState State { get; }

        public DockInteractionController Controller { get; }

        public DockJellyTarget[] Targets => Controller.CurrentTargets.ToArray();

        public bool MoveToItem(int index)
        {
            return MoveToX(Layout.ItemBounds(index).CenterX, Layout.ItemBounds(index).CenterY);
        }

        public bool MoveToX(float x, float? y = null)
        {
            return Controller.Process(DockPointerEvent.At(
                DockPointerAction.Move,
                x,
                y ?? Layout.ItemBounds(0).CenterY,
                DockPointerOrigin.Synthetic));
        }

        public void Leave()
        {
            Controller.Process(DockPointerEvent.WithoutPosition(DockPointerAction.Leave, DockPointerOrigin.Synthetic));
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Controller.Dispose();
            Visuals.Dispose();
            _composition.Dispose();
            _host.Dispose();
        }
    }

    private static void Post(nint handle, uint message, DockRect point, float scale)
    {
        PostAt(handle, message, point.CenterX, point.CenterY, scale);
    }

    private static void PostAt(nint handle, uint message, float xDip, float yDip, float scale)
    {
        var x = (int)MathF.Round(DipScale.ToPixels(xDip, scale));
        var y = (int)MathF.Round(DipScale.ToPixels(yDip, scale));
        var lParam = (nint)(((y & 0xFFFF) << 16) | (x & 0xFFFF));
        Assert.True(Native.PostMessageW(handle, message, 0, lParam));
    }

    private static void Pump(int milliseconds)
    {
        // 拥有线程上没有消息循环在运行：在这里取回并分发投递的消息，Dock 的事件在同一线程上触发。
        var deadline = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < deadline)
        {
            while (Native.PeekMessageW(out var message, 0, 0, 0, 1))
            {
                _ = Native.TranslateMessage(ref message);
                _ = Native.DispatchMessageW(ref message);
            }

            Thread.Sleep(5);
        }
    }

    private static class Native
    {
        internal const uint WmMouseMove = 0x0200;
        internal const uint WmLButtonDown = 0x0201;
        internal const uint WmLButtonUp = 0x0202;
        internal const uint WmRButtonDown = 0x0204;
        internal const uint WmRButtonUp = 0x0205;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Message
        {
            public nint Window;
            public uint Id;
            public nint WParam;
            public nint LParam;
            public uint Time;
            public int X;
            public int Y;
        }

        [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PeekMessageW(out Message message, nint window, uint min, uint max, uint remove);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool TranslateMessage(ref Message message);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint DispatchMessageW(ref Message message);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindow(nint handle);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetDpiForWindow(nint handle);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint CreateRectRgn(int left, int top, int right, int bottom);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetWindowRgn(nint window, nint region);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetRgnBox(nint region, out NativeRect bounds);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteObject(nint handle);
    }
}
