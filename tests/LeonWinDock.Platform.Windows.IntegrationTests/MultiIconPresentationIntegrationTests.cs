using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Interop;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

/// <summary>
/// 同一 renderer 连续创建多个图标节点时的真实呈现门禁。
/// 旧实现让所有 surface 共用一个 CompositionGraphicsDevice，只有首个 surface
/// 会呈现；本测试通过真实窗口截图检查每个节点区域都有非底板像素，避免单图标
/// 测试再次掩盖多 surface 缺陷。
/// </summary>
public sealed class MultiIconPresentationIntegrationTests
{
    private const int NodeCount = 4;
    private const float ItemSizeDip = 48f;
    private const float ItemGapDip = 70f;
    private const float LeftDip = 16f;
    private const float TopDip = 16f;
    private static readonly RgbaColor Background = new(0, 0, 0, 255);
    private static readonly RgbaColor[] PlateColors =
    [
        new(255, 95, 86, 255),
        new(40, 175, 200, 255),
        new(10, 132, 255, 255),
        new(175, 82, 222, 255),
    ];

    [DesktopFact]
    public void SameRendererCreatesFourNodesAndAllAreVisiblyPresented()
    {
        DesktopTestRunner.Run(() =>
        {
            var dpiResult = SetProcessDpiAwarenessContext(new nint(-4));
            Console.WriteLine($"DPI_AWARENESS|setResult={dpiResult}|context={LeonWinDock.Platform.Windows.Display.DpiAwareness.DescribeCurrentContext()}");
            using var host = NativeWindowHost.Create(new WindowOptions
            {
                Title = "LeonWinDock multi-icon gate",
                Width = 480,
                Height = 180,
                X = 300,
                Y = 300,
                Style = WindowStyle.Popup,
                ExtendedStyle = ExtendedWindowStyle.NoRedirectionBitmap,
            });
            using var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            var nodes = new List<CompositionIconNode>(NodeCount);
            try
            {
                composition.Attach(host.Window.Handle);
                var scale = GetDpiForWindow(host.Window.Handle) / 96f;
                var client = host.Window.ClientSize;
                var widthDip = client.Width / scale;
                var heightDip = client.Height / scale;
                composition.Resize(widthDip, heightDip);

                var root = composition.Root;
                var background = composition.CreateSpriteVisual(Background);
                background.SetBounds(0f, 0f, widthDip, heightDip);
                root.AddChild(background);

                var renderer = composition.CreateIconRenderer();
                var asset = LoadNotepadAsset(provider, 96);
                for (var i = 0; i < NodeCount; i++)
                {
                    var x = LeftDip + (i * ItemGapDip);
                    var container = composition.CreateContainerVisual();
                    container.SetBounds(x, TopDip, ItemSizeDip, ItemSizeDip);
                    var plate = composition.CreateRoundedRectangle(
                        ItemSizeDip,
                        ItemSizeDip,
                        12f,
                        PlateColors[i]);
                    container.AddChild(plate);
                    root.AddChild(container);

                    var node = renderer.CreateIconNode(
                        asset.EncodedImage,
                        asset.PixelWidth,
                        asset.PixelHeight,
                        ItemSizeDip);
                    Assert.True(node.IsReady, $"第 {i} 个节点创建时未 Ready。");
                    node.AttachTo(container);
                    node.SetOpacity(1f);
                    nodes.Add(node);
                }

                host.Show();
                Pump(1200);
                SetTopMost(host.Window.Handle);
                Pump(300);
                var pixels = CaptureClient(host.Window.Handle);
                var failures = new List<string>();
                for (var i = 0; i < NodeCount; i++)
                {
                    var region = GetTileRegion(i, scale);
                    var stats = InspectRegion(pixels, client.Width, client.Height, region, PlateColors[i]);
                    Console.WriteLine($"REGION{i}|plate={stats.PlatePixels}|nonPlate={stats.NonPlatePixels}|center=({stats.CenterR},{stats.CenterG},{stats.CenterB})");
                    if (stats.PlatePixels < 80)
                    {
                        failures.Add($"item{i}: platePixels={stats.PlatePixels}，区域未看到底板");
                    }

                    if (stats.NonPlatePixels < 60)
                    {
                        failures.Add($"item{i}: nonPlatePixels={stats.NonPlatePixels}，区域没有真实图标像素");
                    }
                }

                Assert.True(
                    failures.Count == 0,
                    $"多节点真实呈现失败：{string.Join("；", failures)}");
            }
            finally
            {
                foreach (var node in nodes)
                {
                    node.Dispose();
                }

                try
                {
                    composition.ReleaseIconRenderer();
                    composition.Detach();
                }
                catch (Exception exception)
                {
                    Console.WriteLine($"COMPOSITION_CLEANUP_ERROR={exception.Message}");
                }

                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
                SetNotTopMost(host.Window.Handle);
            }
        });
    }

    private static AppIconAsset LoadNotepadAsset(WindowsAppIconProvider provider, int size)
    {
        var result = provider.GetIconAsync(new AppIconRequest
        {
            ItemKind = AppItemKind.Win32Application,
            Icon = new AppIconDescriptor(),
            LaunchTarget = @"%SystemRoot%\System32\notepad.exe",
            TargetPixelSize = size,
        }).GetAwaiter().GetResult();
        Assert.NotNull(result.Asset);
        return result.Asset!;
    }

    private static TileRegion GetTileRegion(int index, float scale)
    {
        var x = (int)MathF.Round((LeftDip + (index * ItemGapDip)) * scale);
        var y = (int)MathF.Round(TopDip * scale);
        var size = (int)MathF.Round(ItemSizeDip * scale);
        // 只检查图标内部区域，避开圆角底板外缘。
        var inset = Math.Max(3, size / 8);
        return new TileRegion(x + inset, y + inset, size - (inset * 2), size - (inset * 2));
    }

    private static RegionStats InspectRegion(
        byte[] pixels,
        int width,
        int height,
        TileRegion region,
        RgbaColor plate)
    {
        var platePixels = 0;
        var nonPlatePixels = 0;
        var centerX = Math.Clamp(region.Left + (region.Width / 2), 0, width - 1);
        var centerY = Math.Clamp(region.Top + (region.Height / 2), 0, height - 1);
        var centerOffset = ((centerY * width) + centerX) * 4;
        var centerR = pixels[centerOffset + 2];
        var centerG = pixels[centerOffset + 1];
        var centerB = pixels[centerOffset];
        for (var y = region.Top; y < region.Bottom; y++)
        {
            if (y < 0 || y >= height)
            {
                continue;
            }

            for (var x = region.Left; x < region.Right; x++)
            {
                if (x < 0 || x >= width)
                {
                    continue;
                }

                var offset = ((y * width) + x) * 4;
                var b = pixels[offset];
                var g = pixels[offset + 1];
                var r = pixels[offset + 2];
                var distance = Math.Max(
                    Math.Abs(r - plate.Red),
                    Math.Max(Math.Abs(g - plate.Green), Math.Abs(b - plate.Blue)));
                if (distance <= 16)
                {
                    platePixels++;
                }
                else
                {
                    nonPlatePixels++;
                }
            }
        }

        return new RegionStats(platePixels, nonPlatePixels, centerR, centerG, centerB);
    }

    private static byte[] CaptureClient(nint hwnd)
    {
        var client = new RECT();
        Assert.True(GetClientRect(hwnd, ref client), "GetClientRect 失败。");
        var width = client.Right - client.Left;
        var height = client.Bottom - client.Top;
        Assert.True(width > 0 && height > 0, "客户区尺寸无效。");

        var origin = new POINT();
        Assert.True(ClientToScreen(hwnd, ref origin), "ClientToScreen 失败。");
        var windowRect = new RECT();
        _ = GetWindowRect(hwnd, ref windowRect);
        var cloaked = 0;
        _ = DwmGetWindowAttribute(hwnd, 14, out cloaked, sizeof(int));
        Console.WriteLine($"CAPTURE|client={width}x{height}|origin={origin.X},{origin.Y}|visible={IsWindowVisible(hwnd)}|cloaked={cloaked}|windowRect={windowRect.Left},{windowRect.Top},{windowRect.Right},{windowRect.Bottom}|exStyle=0x{GetWindowLongPtr(hwnd, -20):X}");

        var screenDc = GetDC(nint.Zero);
        Assert.NotEqual(nint.Zero, screenDc);
        var memoryDc = CreateCompatibleDC(screenDc);
        Assert.NotEqual(nint.Zero, memoryDc);
        var bitmapInfo = new BITMAPINFO
        {
            Header = new BITMAPINFOHEADER
            {
                Size = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                Width = width,
                Height = -height,
                Planes = 1,
                BitCount = 32,
                Compression = 0,
            },
        };
        var bitmap = CreateDIBSection(memoryDc, ref bitmapInfo, 0, out var bits, nint.Zero, 0);
        Assert.NotEqual(nint.Zero, bitmap);
        var previous = SelectObject(memoryDc, bitmap);
        try
        {
            Assert.True(
                BitBlt(memoryDc, 0, 0, width, height, screenDc, origin.X, origin.Y, SRCCOPY),
                "BitBlt 窗口客户区失败。");
            var bytes = new byte[width * height * 4];
            Marshal.Copy(bits, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            _ = SelectObject(memoryDc, previous);
            _ = DeleteObject(bitmap);
            _ = DeleteDC(memoryDc);
            _ = ReleaseDC(nint.Zero, screenDc);
        }
    }

    private static void SetTopMost(nint hwnd)
    {
        var topmost = SetWindowPos(hwnd, new nint(-1), 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpShowWindow);
        var foreground = SetForegroundWindow(hwnd);
        Console.WriteLine($"TOPMOST|result={topmost}|foreground={foreground}|hwnd=0x{hwnd:X}");
    }

    private static void SetNotTopMost(nint hwnd)
    {
        _ = SetWindowPos(hwnd, new nint(-2), 0, 0, 0, 0, SwpNoMove | SwpNoSize);
    }

    private static void Pump(int milliseconds)
    {
        var deadline = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < deadline)
        {
            while (PeekMessageW(out var message, nint.Zero, 0, 0, 1))
            {
                _ = TranslateMessage(ref message);
                _ = DispatchMessageW(ref message);
            }

            Thread.Sleep(2);
        }
    }

    private sealed record TileRegion(int Left, int Top, int Width, int Height)
    {
        internal int Right => Left + Width;
        internal int Bottom => Top + Height;
    }

    private sealed record RegionStats(
        int PlatePixels,
        int NonPlatePixels,
        byte CenterR,
        byte CenterG,
        byte CenterB);

    private const uint SRCCOPY = 0x00CC0020;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpShowWindow = 0x0040;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public BITMAPINFOHEADER Header;
        public uint Colors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public nint Window;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessDpiAwarenessContext(nint value);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint hwnd, ref RECT rect);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(nint hwnd, ref POINT point);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint hwnd, ref RECT rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetWindowLongPtr(nint hwnd, int index);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetDC(nint hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int ReleaseDC(nint hwnd, nint hdc);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        nint hwnd,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hwnd);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreateDIBSection(
        nint hdc,
        ref BITMAPINFO bitmapInfo,
        uint usage,
        out nint bits,
        nint section,
        uint offset);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SelectObject(nint hdc, nint obj);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BitBlt(
        nint destination,
        int x,
        int y,
        int width,
        int height,
        nint source,
        int sourceX,
        int sourceY,
        uint rop);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint obj);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessageW(
        out MSG message,
        nint hwnd,
        uint min,
        uint max,
        uint remove);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref MSG message);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint DispatchMessageW(ref MSG message);
}
