using System.Runtime.InteropServices;
using LeonWinDock.Dock;
using LeonWinDock.Platform.Windows.Display;
using LeonWinDock.Platform.Windows.Interop;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

public sealed class DpiWindowIntegrationTests
{
    private const uint WmDpiChanged = 0x02E0;

    [DesktopFact]
    public void ProcessUsesPerMonitorV2AwarenessContext()
    {
        DesktopTestRunner.Run(() =>
        {
            var awareness = DpiAwareness.TryEnablePerMonitorV2();
            Assert.Equal(DpiAwarenessLevel.PerMonitor, awareness);
            Assert.Equal("PerMonitorV2", DpiAwareness.DescribeCurrentContext());

            using var host = NativeWindowHost.Create(new WindowOptions { Width = 240, Height = 80 });
            Assert.Equal("PerMonitorV2", DpiAwareness.DescribeWindowContext(host.Window.Handle));
        });
    }

    [DesktopFact]
    public void NativeWindowRaisesDpiChangedForProgrammaticMessage()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 320, Height = 200 });
            DpiChangedEventArgs? observed = null;
            host.Window.DpiChanged += (_, e) => observed = e;

            SendDpiMessage(host.Window.Handle, 120);

            Assert.NotNull(observed);
            Assert.Equal(120u, observed.Dpi);
        });
    }

    [DesktopFact]
    public void DpiMessageFilterHandlesRealMessageShape()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 320, Height = 200 });
            Assert.True(host.Window.InstallDpiMessageFilter());
            Assert.Equal("CallWndProcHook", host.Window.DpiFilterMode);

            DpiChangedEventArgs? observed = null;
            host.Window.DpiChanged += (_, e) => observed = e;

            SendDpiMessage(host.Window.Handle, 120);

            Assert.NotNull(observed);
            Assert.Equal(120u, observed.Dpi);
        });
    }

    [DesktopFact]
    public void DockWindowRecomputesPlacementOnDpiChange()
    {
        DesktopTestRunner.Run(() =>
        {
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock DPI 窗口测试（自动关闭）",
                TopMost = false,
            };
            using var window = DockWindow.Create(options);
            window.Show();

            DockDpiChangedEventArgs? observed = null;
            window.DpiChanged += (_, e) => observed = e;
            SendDpiMessage(window.Handle, 120);

            Assert.NotNull(observed);
            Assert.Equal(1.25f, observed.Scale, 3);
            Assert.Equal(1.25f, window.Scale, 3);
            Assert.Equal(observed.Placement, window.Placement);
            var layout = DockLayout.ArrangeDockBar(
                options.Layout,
                options.Items.Count,
                options.PanelWidthDip,
                options.PanelHeightDip);
            Assert.Equal(
                DipScale.ToPixels(layout.PanelWidth, 1.25f),
                window.Placement.Width);
            Assert.Equal(
                DipScale.ToPixels(layout.WindowHeight, 1.25f),
                window.Placement.Height);
        });
    }

    [DesktopFact]
    public void DockModuleAppliesDpiWithoutIconLayer()
    {
        DesktopTestRunner.Run(() =>
        {
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock DPI 模块测试（自动关闭）",
                TopMost = false,
                Items = DockItemCatalog.CreatePlaceholders(1),
            };
            using var dock = new DockModule(options);
            dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
            dock.Show();
            var handle = dock.GetDiagnostics().WindowHandle;
            Assert.NotEqual(0, handle);
            dock.ApplyDpiForTest(120);
            Assert.Equal(1.25f, dock.GetDiagnostics().Scale, 3);
        });
    }

    private static nint SendDpiMessage(nint handle, int dpi)
    {
        var pointer = CreateSuggestedBounds(dpi);
        try
        {
            return SendMessage(handle, WmDpiChanged, PackDpi(dpi), pointer);
        }
        finally
        {
            Marshal.FreeHGlobal(pointer);
        }
    }

    private static int PackDpi(int dpi) => (dpi << 16) | dpi;

    private static nint CreateSuggestedBounds(int dpi)
    {
        // WM_DPICHANGED 的 lParam 必须是有效 RECT 指针；Windows App SDK 的窗口子类也会读取它。
        var scale = dpi / 96f;
        var suggested = new NativeRect
        {
            Left = 100,
            Top = 100,
            Right = 100 + Math.Max(1, DipScale.ToPixels(620f, scale)),
            Bottom = 100 + Math.Max(1, DipScale.ToPixels(80f, scale)),
        };
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf<NativeRect>());
        Marshal.StructureToPtr(suggested, pointer, false);
        return pointer;
    }

    private static nint SendMessage(nint handle, uint message, int wParam, nint lParam)
        => Native.SendMessageW(handle, message, wParam, lParam);

    private static class Native
    {
        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);
    }
}
