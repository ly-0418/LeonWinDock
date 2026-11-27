using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

public sealed class IconNodeReleaseSoakTests
{
    private const int Iterations = 1000;
    private static readonly string[] CsvHeader =
    [
        "phase,activeIconNodes,privateBytes,gdiHandles,userHandles,gpuLocal,gpuNonLocal,hr",
    ];

    [DesktopFact]
    public void ThousandCreateDrawDisposeDoesNotGrowHandlesOrPrivateBytesMonotonically()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 320, Height = 200 });
            using var composition = new CompositionHost();
            var provider = new WindowsAppIconProvider();
            var process = Process.GetCurrentProcess();
            using var gpu = new GpuMemoryProbe();
            var samples = new List<SoakSample>(capacity: 12);
            try
            {
                composition.Attach(host.Window.Handle);
                composition.Resize(320f, 200f);
                var renderer = composition.CreateIconRenderer();
                var asset = LoadAsset(provider, 64);

                // 预热：把 WIC/D2D 的首次路径和进程级缓存从基线中排除。
                for (var warmup = 0; warmup < 10; warmup++)
                {
                    CreateDrawDispose(renderer, composition, asset);
                }

                for (var iteration = 0; iteration <= Iterations; iteration++)
                {
                    if (iteration % 100 == 0)
                    {
                        renderer.Trim();
                        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                        GC.WaitForPendingFinalizers();
                        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                        samples.Add(Capture(process, iteration, composition.ActiveIconNodeCount, gpu));
                    }

                    if (iteration < Iterations)
                    {
                        CreateDrawDispose(renderer, composition, asset);
                    }
                }

                renderer.Trim();
                samples.Add(Capture(process, Iterations, composition.ActiveIconNodeCount, gpu));
                Assert.Equal(0, composition.ActiveIconNodeCount);

                // 宿主 Dispose 后必须归零；句柄/Private/GPU 在清理后再和初始基线比较。
                composition.ReleaseIconRenderer();
                composition.Detach();
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                samples.Add(Capture(process, Iterations + 1, composition.ActiveIconNodeCount, gpu));
                Assert.Equal(0, composition.ActiveIconNodeCount);

                var dataPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Temp",
                    "LeonWinDockGate1B",
                    "output",
                    "icon-soak-release.csv");
                Directory.CreateDirectory(Path.GetDirectoryName(dataPath)!);
                File.WriteAllLines(
                    dataPath,
                    CsvHeader.Concat(samples.Select(sample => sample.ToCsv())));

                Assert.True(samples[^1].GdiHandles <= samples[0].GdiHandles,
                    $"Dispose 后 GDI 句柄为 {samples[^1].GdiHandles}，初始 {samples[0].GdiHandles}。");
                Assert.True(samples[^1].UserHandles <= samples[0].UserHandles,
                    $"Dispose 后 USER 句柄为 {samples[^1].UserHandles}，初始 {samples[0].UserHandles}。");
                Assert.True(samples[^1].PrivateBytes <= samples[0].PrivateBytes + (32L * 1024 * 1024),
                    $"Dispose 后 Private Bytes 为 {samples[^1].PrivateBytes}，初始 {samples[0].PrivateBytes}。");
                Assert.True(samples[^1].GpuLocal <= samples[0].GpuLocal,
                    $"Dispose 后 GPU Local 为 {samples[^1].GpuLocal}，初始 {samples[0].GpuLocal}。");
                Assert.True(samples[^1].GpuNonLocal <= samples[0].GpuNonLocal,
                    $"Dispose 后 GPU NonLocal 为 {samples[^1].GpuNonLocal}，初始 {samples[0].GpuNonLocal}。");
                Assert.False(
                    IsStrictlyIncreasing(samples.Select(sample => (long)sample.UserHandles)),
                    "USER 句柄在全部采样点严格单调增长。");
                Assert.False(
                    IsStrictlyIncreasing(samples.Select(sample => (long)sample.GdiHandles)),
                    "GDI 句柄在全部采样点严格单调增长。");
                Assert.False(
                    IsStrictlyIncreasing(samples.Select(sample => sample.PrivateBytes)),
                    "Private Bytes 在全部采样点严格单调增长。");
            }
            finally
            {
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    private static void CreateDrawDispose(
        CompositionPngRenderer renderer,
        CompositionHost composition,
        AppIconAsset asset)
    {
        var node = renderer.CreateIconNode(asset.EncodedImage, asset.PixelWidth, asset.PixelHeight, 48f);
        try
        {
            node.AttachTo(composition.Root);
            node.SetOpacity(1f);
            Assert.True(node.IsReady);
        }
        finally
        {
            node.Dispose();
        }
    }

    private static bool IsStrictlyIncreasing(IEnumerable<long> values)
    {
        using var iterator = values.GetEnumerator();
        if (!iterator.MoveNext())
        {
            return false;
        }

        var previous = iterator.Current;
        var hasPair = false;
        while (iterator.MoveNext())
        {
            hasPair = true;
            if (iterator.Current <= previous)
            {
                return false;
            }

            previous = iterator.Current;
        }

        return hasPair;
    }

    private static AppIconAsset LoadAsset(WindowsAppIconProvider provider, int pixelSize)
    {
        var result = provider.GetIconAsync(new AppIconRequest
        {
            ItemKind = AppItemKind.Win32Application,
            Icon = new AppIconDescriptor(),
            LaunchTarget = @"%SystemRoot%\System32\notepad.exe",
            TargetPixelSize = pixelSize,
        }).GetAwaiter().GetResult();
        Assert.NotNull(result.Asset);
        return result.Asset!;
    }

    private static SoakSample Capture(Process process, int iteration, int activeNodes, GpuMemoryProbe gpu)
    {
        process.Refresh();
        var (gpuLocal, gpuNonLocal) = gpu.Query();
        return new SoakSample(
            iteration,
            activeNodes,
            process.PrivateMemorySize64,
            GetGuiResources(GetCurrentProcess(), 0),
            GetGuiResources(GetCurrentProcess(), 1),
            gpuLocal,
            gpuNonLocal,
            0);
    }

    private sealed record SoakSample(
        int Iteration,
        int ActiveNodes,
        long PrivateBytes,
        uint GdiHandles,
        uint UserHandles,
        long GpuLocal,
        long GpuNonLocal,
        int HResult)
    {
        internal string ToCsv() => string.Join(
            ',',
            Iteration.ToString(CultureInfo.InvariantCulture),
            ActiveNodes.ToString(CultureInfo.InvariantCulture),
            PrivateBytes.ToString(CultureInfo.InvariantCulture),
            GdiHandles.ToString(CultureInfo.InvariantCulture),
            UserHandles.ToString(CultureInfo.InvariantCulture),
            GpuLocal.ToString(CultureInfo.InvariantCulture),
            GpuNonLocal.ToString(CultureInfo.InvariantCulture),
            HResult.ToString(CultureInfo.InvariantCulture));
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetGuiResources(nint process, uint flags);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetCurrentProcess();
}
