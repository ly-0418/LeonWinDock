using System.Runtime.InteropServices;
using LeonWinDock.Dock;
using LeonWinDock.Platform.Windows.Composition;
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
                Assert.Equal(620f, running.PanelWidthDip);
                Assert.Equal(80f, running.PanelHeightDip);
                Assert.Equal(48f, running.ItemSizeDip);

                // 窗口尺寸等于面板尺寸按窗口 DPI 换算后的物理像素。
                Assert.Equal(DipScale.ToPixels(620f, running.Scale), running.WindowWidth);
                Assert.Equal(DipScale.ToPixels(80f, running.Scale), running.WindowHeight);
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
    public void CompositionAcceptsAVisualNodeForEachLayoutItem()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 620, Height = 80 });
            using var composition = new CompositionHost();

            composition.Attach(host.Window.Handle);
            composition.Resize(620f, 80f);

            var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 620f, 80f);
            var panel = composition.CreateRoundedRectangle(620f, 80f, 26f, new RgbaColor(246, 246, 248, 184));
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
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 620, Height = 80 });
            var layout = DockLayout.Arrange(DockLayoutOptions.Default, 8, 620f, 80f);
            var state = new DockInteractionState(DockLayoutOptions.Default);
            var invoked = new List<int>();
            state.ItemInvoked += invoked.Add;
            var applied = new List<(int Index, float Scale)>();
            using var controller = new DockInteractionController(
                layout,
                state,
                new DockAnimationTiming(),
                (index, scale, _) => applied.Add((index, scale)));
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

    private static void Post(nint handle, uint message, DockRect point, float scale)
    {
        var x = (int)MathF.Round(DipScale.ToPixels(point.CenterX, scale));
        var y = (int)MathF.Round(DipScale.ToPixels(point.CenterY, scale));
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
    }
}
