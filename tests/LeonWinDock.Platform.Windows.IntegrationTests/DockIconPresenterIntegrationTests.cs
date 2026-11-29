using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;
using LeonWinDock.Dock;
using LeonWinDock.Platform.Windows.Apps;
using LeonWinDock.Platform.Windows.Composition;
using LeonWinDock.Platform.Windows.Display;
using LeonWinDock.Platform.Windows.Windowing;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

public sealed class DockIconPresenterIntegrationTests
{
    [DesktopFact]
    public void DockModuleSwitchesGlyphToReadyIcon()
    {
        DesktopTestRunner.Run(() =>
        {
            var scale = DisplayMetrics.GetPrimary().Scale;
            var bucket = DockIconTarget.Resolve(48f, 1.3f, scale);
            var asset = LoadAsset(bucket);
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock 图标集成测试（自动关闭）",
                TopMost = false,
                Items = DockItemCatalog.CreatePlaceholders(1),
            };
            var binding = BindingForNotepad();
            var provider = new ImmediateIconProvider(new AppIconResult { Asset = asset });
            using var dock = new DockModule(options, null, provider, [binding]);
            try
            {
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Show();
                Assert.True(dock.IsIconReadyForTest(0));
                Assert.False(dock.IsGlyphVisibleForTest(0));
                Assert.False(dock.IsPlateVisibleForTest(0));
                Assert.Equal(bucket, dock.IconPixelWidthForTest(0));
                Assert.Equal(bucket, dock.TargetPixelSizeForTest(0));
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void PlaceholderWithoutBindingKeepsPlateVisible()
    {
        DesktopTestRunner.Run(() =>
        {
            var scale = DisplayMetrics.GetPrimary().Scale;
            var bucket = DockIconTarget.Resolve(48f, 1.3f, scale);
            var asset = LoadAsset(bucket);
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock 占位 plate 测试（自动关闭）",
                TopMost = false,
                Items = DockItemCatalog.CreatePlaceholders(2),
            };
            var provider = new ImmediateIconProvider(new AppIconResult { Asset = asset });
            using var dock = new DockModule(options, null, provider, [BindingForNotepad()]);
            try
            {
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Show();
                Assert.True(dock.IsIconReadyForTest(0));
                Assert.False(dock.IsPlateVisibleForTest(0));
                Assert.False(dock.IsIconReadyForTest(1));
                Assert.True(dock.IsGlyphVisibleForTest(1));
                Assert.True(dock.IsPlateVisibleForTest(1));
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void FailureKeepsGlyphVisible()
    {
        DesktopTestRunner.Run(() =>
        {
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock 图标失败测试（自动关闭）",
                TopMost = false,
                Items = DockItemCatalog.CreatePlaceholders(1),
            };
            var provider = new ImmediateIconProvider(new AppIconResult
            {
                Failure = new AppIconFailure
                {
                    Kind = AppIconFailureKind.SourceNotFound,
                    Message = "测试失败",
                },
            });
            using var dock = new DockModule(options, null, provider, [BindingForNotepad()]);
            try
            {
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Show();
                Assert.False(dock.IsIconReadyForTest(0));
                Assert.True(dock.IsGlyphVisibleForTest(0));
                Assert.True(dock.IsPlateVisibleForTest(0));
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void PresenterReplacesOldIconOnlyAfterNewNodeReady()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 320, Height = 200 });
            using var composition = new CompositionHost();
            composition.Attach(host.Window.Handle);
            composition.Resize(320f, 200f);
            var renderer = composition.CreateIconRenderer();

            var scale = DisplayMetrics.GetPrimary().Scale;
            var initialBucket = DockIconTarget.Resolve(48f, 1.3f, scale);
            var nextScale = scale == 1f ? 1.25f : 1f;
            var nextBucket = DockIconTarget.Resolve(48f, 1.3f, nextScale);
            Assert.NotEqual(initialBucket, nextBucket);
            var assets = LoadAssets(initialBucket, nextBucket);

            var deform = composition.CreateContainerVisual();
            deform.SetBounds(0f, 0f, 48f, 48f);
            composition.Root.AddChild(deform);
            var plate = AddPlate(composition, deform);
            var glyph = composition.CreateRoundedRectangle(18f, 18f, 9f, new RgbaColor(255, 255, 255, 255));
            glyph.SetBounds(15f, 15f, 18f, 18f);
            deform.AddChild(glyph);

            var provider = new BucketIconProvider(assets);
            var presenter = new DockIconPresenter(
                renderer,
                provider,
                action =>
                {
                    action();
                    return true;
                },
                Environment.CurrentManagedThreadId,
                BindingForNotepad(),
                1,
                1,
                initialBucket,
                48f,
                scale,
                1.3f,
                deform,
                plate,
                glyph,
                null);
            try
            {
                Assert.True(presenter.IsPlateVisible);
                presenter.Start();
                Assert.True(presenter.HasNode);
                Assert.False(presenter.IsGlyphVisible);
                Assert.False(presenter.IsPlateVisible);
                Assert.Equal(initialBucket, presenter.PixelWidth);

                presenter.UpdateDpi(nextScale, 48f, 2);
                Assert.True(presenter.HasNode);
                Assert.False(presenter.IsGlyphVisible);
                Assert.False(presenter.IsPlateVisible);
                Assert.Equal(nextBucket, presenter.PixelWidth);
            }
            finally
            {
                presenter.Dispose();
                composition.ReleaseIconRenderer();
                composition.Detach();
            }
        });
    }

    [DesktopFact]
    public void LateResultAfterPresenterDisposeIsDropped()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 320, Height = 200 });
            using var composition = new CompositionHost();
            composition.Attach(host.Window.Handle);
            composition.Resize(320f, 200f);
            var renderer = composition.CreateIconRenderer();
            var scale = DisplayMetrics.GetPrimary().Scale;
            var bucket = DockIconTarget.Resolve(48f, 1.3f, scale);
            var asset = LoadAsset(bucket);

            var deform = composition.CreateContainerVisual();
            deform.SetBounds(0f, 0f, 48f, 48f);
            composition.Root.AddChild(deform);
            var plate = AddPlate(composition, deform);
            var glyph = composition.CreateRoundedRectangle(18f, 18f, 9f, new RgbaColor(255, 255, 255, 255));
            glyph.SetBounds(15f, 15f, 18f, 18f);
            deform.AddChild(glyph);

            var provider = new PendingIconProvider();
            var queue = new ConcurrentQueue<Action>();
            var presenter = new DockIconPresenter(
                renderer,
                provider,
                action =>
                {
                    queue.Enqueue(action);
                    return true;
                },
                Environment.CurrentManagedThreadId,
                BindingForNotepad(),
                1,
                1,
                bucket,
                48f,
                scale,
                1.3f,
                deform,
                plate,
                glyph,
                null);
            presenter.Start();
            presenter.Dispose();
            provider.Complete(new AppIconResult { Asset = asset });

            Assert.True(SpinWait.SpinUntil(() => !queue.IsEmpty, TimeSpan.FromSeconds(3)));
            while (queue.TryDequeue(out var action))
            {
                action();
            }

            Assert.False(presenter.HasNode);
            composition.ReleaseIconRenderer();
            composition.Detach();
        });
    }

    [DesktopFact]
    public void DockModuleAppliesProgrammaticDpiChanges()
    {
        DesktopTestRunner.Run(() =>
        {
            var initialScale = DisplayMetrics.GetPrimary().Scale;
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock 在线 DPI 测试（自动关闭）",
                TopMost = false,
                Items = DockItemCatalog.CreatePlaceholders(1),
            };
            var provider = new WindowsAppIconProvider();
            using var dock = new DockModule(options, null, provider, [BindingForNotepad()]);
            try
            {
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Show();
                var expected = DockIconTarget.Resolve(48f, 1.3f, initialScale);
                Assert.True(PumpUntil(() => dock.IconPixelWidthForTest(0) == expected, 10_000));

                foreach (var dpi in DpiLevels)
                {
                    var scale = dpi / 96f;
                    dock.ApplyDpiForTest(dpi);
                    expected = DockIconTarget.Resolve(48f, 1.3f, scale);
                    Assert.True(
                        PumpUntil(() => dock.TargetPixelSizeForTest(0) == expected, 5_000),
                        $"DPI {dpi} 未更新目标桶，当前 {dock.TargetPixelSizeForTest(0)}，期望 {expected}。");
                    Assert.True(
                        PumpUntil(() => dock.IconPixelWidthForTest(0) == expected, 10_000),
                        $"DPI {dpi} 未生成目标图标，当前 {dock.IconPixelWidthForTest(0)}，期望 {expected}。");
                    Assert.Equal(48f, dock.DisplaySizeDipForTest(0), 3);
                    Assert.True(
                        dock.IconPixelWidthForTest(0) >= (int)MathF.Ceiling(48f * 1.3f * scale),
                        $"DPI {dpi} 源像素 {dock.IconPixelWidthForTest(0)} 小于可见 hover 峰值，出现向上超采样。");
                    Assert.Equal(scale, dock.GetDiagnostics().Scale, 3);
                    Assert.False(dock.IsGlyphVisibleForTest(0));
                    Assert.False(dock.IsPlateVisibleForTest(0));
                }
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void DockModuleRecoversFromInjectedDeviceLost()
    {
        DesktopTestRunner.Run(() =>
        {
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock 设备丢失恢复测试（自动关闭）",
                TopMost = false,
                Items = DockItemCatalog.CreatePlaceholders(1),
            };
            var provider = new WindowsAppIconProvider();
            using var dock = new DockModule(options, null, provider, [BindingForNotepad()]);
            try
            {
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Show();
                var bucket = DockIconTarget.Resolve(48f, 1.3f, DisplayMetrics.GetPrimary().Scale);
                Assert.True(PumpUntil(() => dock.IconPixelWidthForTest(0) == bucket, 10_000));
                Assert.False(dock.IsGlyphVisibleForTest(0));

                dock.ForceIconDeviceLostForTest(unchecked((int)0x887A0005));
                Assert.True(PumpUntil(() => dock.IsGlyphVisibleForTest(0), 5_000));
                Assert.True(dock.IsPlateVisibleForTest(0));
                Assert.True(PumpUntil(() => !dock.IconRendererIsLostForTest, 10_000));
                Assert.False(dock.IconRecoveryFailedForTest);
                Assert.True(PumpUntil(() => dock.IconPixelWidthForTest(0) == bucket, 15_000));
                Assert.False(dock.IsGlyphVisibleForTest(0));
                Assert.False(dock.IsPlateVisibleForTest(0));
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void DockModuleDoesNotRetryWhenRendererRebuildFails()
    {
        DesktopTestRunner.Run(() =>
        {
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock 设备丢失重建失败测试（自动关闭）",
                TopMost = false,
                Items = DockItemCatalog.CreatePlaceholders(1),
            };
            var provider = new WindowsAppIconProvider();
            using var dock = new DockModule(options, null, provider, [BindingForNotepad()]);
            try
            {
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Show();
                var bucket = DockIconTarget.Resolve(48f, 1.3f, DisplayMetrics.GetPrimary().Scale);
                Assert.True(PumpUntil(() => dock.IconPixelWidthForTest(0) == bucket, 10_000));

                dock.FailNextIconRendererRebuildForTest();
                dock.ForceIconDeviceLostForTest(unchecked((int)0x887A0005));
                Assert.True(PumpUntil(() => dock.IconRecoveryFailedForTest, 10_000));
                Assert.Equal(1, dock.IconRecoveryAttemptsForTest);
                Assert.True(dock.IsGlyphVisibleForTest(0));
                Assert.True(dock.IsPlateVisibleForTest(0));
                Assert.Equal(0, dock.IconPixelWidthForTest(0));
                Pump(600);
                Assert.Equal(1, dock.IconRecoveryAttemptsForTest);
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void DockModuleLoadsTwentyIconsWithoutLosingNodes()
    {
        DesktopTestRunner.Run(() =>
        {
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock 20 图标回归测试（自动关闭）",
                TopMost = false,
                Items = DockItemCatalog.CreatePlaceholders(20),
            };
            var bindings = Enumerable.Range(0, 20)
                .Select(index => new DockIconBinding(
                    AppItemKind.Win32Application,
                    new AppIconDescriptor(),
                    (index % 8) switch
                    {
                        0 => @"%SystemRoot%\System32\notepad.exe",
                        1 => @"%SystemRoot%\explorer.exe",
                        2 => @"%SystemRoot%\System32\cmd.exe",
                        3 => @"%SystemRoot%\System32\calc.exe",
                        4 => @"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe",
                        5 => @"%SystemRoot%\System32\taskmgr.exe",
                        6 => @"%SystemRoot%\System32\control.exe",
                        _ => @"%SystemRoot%\System32\mstsc.exe",
                    }))
                .ToArray();
            var provider = new WindowsAppIconProvider();
            using var dock = new DockModule(options, null, provider, bindings);
            try
            {
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Show();
                Assert.True(
                    PumpUntil(() => dock.GetDiagnostics().ReadyIconCount == 20, 20_000),
                    $"20 个图标未全部就绪：{dock.GetDiagnostics().ReadyIconCount}/20。");
                Assert.Equal(0, dock.GetDiagnostics().PendingIconCount);
                Assert.Equal(20, dock.GetDiagnostics().IconNodeCount);
                for (var index = 0; index < 20; index++)
                {
                    Assert.False(dock.IsPlateVisibleForTest(index), $"item{index} plate 应已隐藏。");
                }
            }
            finally
            {
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });
    }

    [DesktopFact]
    public void PendingResultKeepsGlyphUntilNodeIsReady()
    {
        DesktopTestRunner.Run(() =>
        {
            using var host = NativeWindowHost.Create(new WindowOptions { Width = 320, Height = 200 });
            using var composition = new CompositionHost();
            composition.Attach(host.Window.Handle);
            composition.Resize(320f, 200f);
            var renderer = composition.CreateIconRenderer();
            var scale = DisplayMetrics.GetPrimary().Scale;
            var bucket = DockIconTarget.Resolve(48f, 1.3f, scale);
            var asset = LoadAsset(bucket);

            var deform = composition.CreateContainerVisual();
            deform.SetBounds(0f, 0f, 48f, 48f);
            composition.Root.AddChild(deform);
            var plate = AddPlate(composition, deform);
            var glyph = composition.CreateRoundedRectangle(18f, 18f, 9f, new RgbaColor(255, 255, 255, 255));
            glyph.SetBounds(15f, 15f, 18f, 18f);
            deform.AddChild(glyph);

            var provider = new PendingIconProvider();
            var queue = new ConcurrentQueue<Action>();
            var presenter = new DockIconPresenter(
                renderer,
                provider,
                action =>
                {
                    queue.Enqueue(action);
                    return true;
                },
                Environment.CurrentManagedThreadId,
                BindingForNotepad(),
                1,
                1,
                bucket,
                48f,
                scale,
                1.3f,
                deform,
                plate,
                glyph,
                null);
            try
            {
                presenter.Start();
                Assert.False(presenter.HasNode);
                Assert.True(presenter.IsGlyphVisible);
                Assert.True(presenter.IsPlateVisible);

                provider.Complete(new AppIconResult { Asset = asset });
                Assert.True(SpinWait.SpinUntil(() => !queue.IsEmpty, TimeSpan.FromSeconds(3)));
                while (queue.TryDequeue(out var action))
                {
                    action();
                }

                Assert.True(presenter.HasNode);
                Assert.False(presenter.IsGlyphVisible);
                Assert.False(presenter.IsPlateVisible);
            }
            finally
            {
                presenter.Dispose();
                composition.ReleaseIconRenderer();
                composition.Detach();
            }
        });
    }

    [DesktopFact]
    public void DockRecreationDoesNotReuseOldIconNodes()
    {
        DesktopTestRunner.Run(() =>
        {
            var scale = DisplayMetrics.GetPrimary().Scale;
            var bucket = DockIconTarget.Resolve(48f, 1.3f, scale);
            var asset = LoadAsset(bucket);
            var options = new DockOptions
            {
                WindowTitle = "LeonWinDock 重建测试（自动关闭）",
                TopMost = false,
                Items = DockItemCatalog.CreatePlaceholders(1),
            };
            var provider = new ImmediateIconProvider(new AppIconResult { Asset = asset });

            for (var round = 0; round < 2; round++)
            {
                using var dock = new DockModule(options, null, provider, [BindingForNotepad()]);
                dock.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
                dock.Show();
                Assert.True(dock.IsIconReadyForTest(0));
                dock.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
        });
    }

    private static DockIconBinding BindingForNotepad() =>
        new(
            AppItemKind.Win32Application,
            new AppIconDescriptor(),
            @"%SystemRoot%\System32\notepad.exe");

    private static CompositionVisualNode AddPlate(
        CompositionHost composition,
        CompositionVisualNode deform,
        float size = 48f)
    {
        var plate = composition.CreateRoundedRectangle(
            size,
            size,
            size * 0.28f,
            new RgbaColor(255, 95, 86, 255));
        plate.SetBounds(0f, 0f, size, size);
        deform.AddChild(plate);
        return plate;
    }

    private static readonly int[] DpiLevels = [96, 120, 144, 192];

    private static bool PumpUntil(Func<bool> condition, int timeoutMilliseconds)
    {
        var deadline = Environment.TickCount64 + timeoutMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            Pump(20);
            if (condition())
            {
                return true;
            }
        }

        return condition();
    }

    private static void Pump(int milliseconds)
    {
        var deadline = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < deadline)
        {
            while (Native.PeekMessageW(out var message, 0, 0, 0, 1))
            {
                _ = Native.TranslateMessage(ref message);
                _ = Native.DispatchMessageW(ref message);
            }

            Thread.Sleep(2);
        }
    }

    private static class Native
    {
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

        [DllImport("user32.dll", ExactSpelling = true)]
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
    }


    private static AppIconAsset LoadAsset(int pixelSize)
    {
        var provider = new WindowsAppIconProvider();
        try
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
        finally
        {
            provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static Dictionary<int, AppIconAsset> LoadAssets(params int[] pixelSizes)
    {
        var provider = new WindowsAppIconProvider();
        try
        {
            var assets = new Dictionary<int, AppIconAsset>();
            foreach (var pixelSize in pixelSizes)
            {
                var result = provider.GetIconAsync(new AppIconRequest
                {
                    ItemKind = AppItemKind.Win32Application,
                    Icon = new AppIconDescriptor(),
                    LaunchTarget = @"%SystemRoot%\System32\notepad.exe",
                    TargetPixelSize = pixelSize,
                }).GetAwaiter().GetResult();
                Assert.NotNull(result.Asset);
                assets[pixelSize] = result.Asset!;
            }

            return assets;
        }
        finally
        {
            provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private sealed class ImmediateIconProvider(AppIconResult result) : IAppIconProvider
    {
        public int Calls { get; private set; }

        public Task<AppIconResult> GetIconAsync(
            AppIconRequest request,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(result);
        }
    }

    private sealed class BucketIconProvider(Dictionary<int, AppIconAsset> assets) : IAppIconProvider
    {
        public Task<AppIconResult> GetIconAsync(
            AppIconRequest request,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var asset = assets[request.TargetPixelSize];
            return Task.FromResult(new AppIconResult { Asset = asset });
        }
    }

    private sealed class PendingIconProvider : IAppIconProvider
    {
        private readonly TaskCompletionSource<AppIconResult> _completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<AppIconResult> GetIconAsync(
            AppIconRequest request,
            CancellationToken cancellationToken = default)
            => _completion.Task;

        public void Complete(AppIconResult result) => _completion.TrySetResult(result);
    }
}
