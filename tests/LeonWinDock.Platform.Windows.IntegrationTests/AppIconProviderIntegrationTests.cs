using System.Reflection;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

public sealed class AppIconProviderIntegrationTests
{
    [DesktopFact]
    public void NotepadExecutableProducesSquarePng()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var result = provider.GetIconAsync(Request(
                AppItemKind.Win32Application,
                @"%SystemRoot%\System32\notepad.exe",
                64)).GetAwaiter().GetResult();

            Assert.True(result.IsSuccess, Describe(result));
            Assert.Equal(64, result.Asset!.PixelWidth);
            Assert.Equal(64, result.Asset.PixelHeight);
            AssertPngSignature(result.Asset.EncodedImage.Span);
        }));
    }

    [DesktopFact]
    public void NotepadPackageLogoUsesIconReferenceWithoutChangingExecutableLaunchTarget()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var result = provider.GetIconAsync(new AppIconRequest
            {
                ItemKind = AppItemKind.PackagedApplication,
                Icon = new AppIconDescriptor
                {
                    Kind = AppIconSourceKind.PackagedApplication,
                    Reference = "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App",
                },
                LaunchTarget = @"%SystemRoot%\System32\notepad.exe",
                TargetPixelSize = 64,
            }).GetAwaiter().GetResult();

            Assert.True(result.IsSuccess, Describe(result));
            Assert.Equal(64, result.Asset!.PixelWidth);
            Assert.Equal(64, result.Asset.PixelHeight);
            AssertPngSignature(result.Asset.EncodedImage.Span);
        }));
    }

    [DesktopFact]
    public void StockFolderIconProducesPng()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var result = provider.GetIconAsync(new AppIconRequest
            {
                ItemKind = AppItemKind.BuiltInSystemItem,
                Icon = new AppIconDescriptor
                {
                    Kind = AppIconSourceKind.BuiltIn,
                    Reference = "stock:folder",
                },
                LaunchTarget = "stock:folder",
                TargetPixelSize = 64,
            }).GetAwaiter().GetResult();

            Assert.True(result.IsSuccess, Describe(result));
            AssertPngSignature(result.Asset!.EncodedImage.Span);
        }));
    }

    [DesktopFact]
    public void InstalledStickyNotesProducesPng()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var result = provider.GetIconAsync(new AppIconRequest
            {
                ItemKind = AppItemKind.PackagedApplication,
                Icon = new AppIconDescriptor(),
                LaunchTarget = "Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe!App",
                TargetPixelSize = 64,
            }).GetAwaiter().GetResult();

            Assert.True(result.IsSuccess, Describe(result));
            AssertPngSignature(result.Asset!.EncodedImage.Span);
        }));
    }

    [DesktopFact]
    public void InstalledPackagedApplicationProducesPng()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var result = provider.GetIconAsync(new AppIconRequest
            {
                ItemKind = AppItemKind.PackagedApplication,
                Icon = new AppIconDescriptor(),
                LaunchTarget = "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
                TargetPixelSize = 64,
            }).GetAwaiter().GetResult();

            Assert.True(result.IsSuccess, Describe(result));
            AssertPngSignature(result.Asset!.EncodedImage.Span);
        }));
    }

    [DesktopFact]
    public void MissingExecutableReturnsSourceNotFoundWithHResult()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var missing = Path.Combine(Path.GetTempPath(), "leonwindock-missing-" + Guid.NewGuid().ToString("N") + ".exe");
            var result = provider.GetIconAsync(Request(
                AppItemKind.Win32Application,
                missing,
                64)).GetAwaiter().GetResult();

            Assert.False(result.IsSuccess);
            Assert.NotNull(result.Failure);
            Assert.Equal(AppIconFailureKind.SourceNotFound, result.Failure!.Kind);
            Assert.Contains("80070002", result.Failure.Message, StringComparison.OrdinalIgnoreCase);
        }));
    }

    [DesktopFact]
    public void InvalidTargetSizeIsRejectedWithoutQueueing()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var result = provider.GetIconAsync(Request(
                AppItemKind.Win32Application,
                @"%SystemRoot%\System32\notepad.exe",
                257)).GetAwaiter().GetResult();

            Assert.False(result.IsSuccess);
            Assert.Equal(AppIconFailureKind.InvalidRequest, result.Failure!.Kind);
        }));
    }

    [DesktopFact]
    public void ConcurrentSameRequestIsCoalescedAndCached()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var request = Request(
                AppItemKind.Win32Application,
                @"%SystemRoot%\System32\notepad.exe",
                64);
            var tasks = Enumerable.Range(0, 10)
                .Select(_ => provider.GetIconAsync(request))
                .ToArray();
            var results = Task.WhenAll(tasks).GetAwaiter().GetResult();

            Assert.All(results, result => Assert.True(result.IsSuccess, Describe(result)));
            var count = (long)typeof(WindowsAppIconProvider)
                .GetProperty("ExtractionCount", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(provider)!;
            Assert.Equal(1, count);
        }));
    }

    [DesktopFact]
    public void CanceledRequestDoesNotSuppressSharedExtraction()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var request = Request(
                AppItemKind.Win32Application,
                @"%SystemRoot%\System32\notepad.exe",
                64);
            using var canceled = new CancellationTokenSource();
            canceled.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() =>
                provider.GetIconAsync(request, canceled.Token).GetAwaiter().GetResult());

            var result = provider.GetIconAsync(request).GetAwaiter().GetResult();
            Assert.True(result.IsSuccess, Describe(result));
        }));
    }

    [DesktopFact]
    public void DisposedProviderRejectsNewRequests()
    {
        DesktopTestRunner.Run(() =>
        {
            var provider = new WindowsAppIconProvider();
            provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
            Assert.Throws<ObjectDisposedException>(() =>
                provider.GetIconAsync(Request(
                    AppItemKind.Win32Application,
                    @"%SystemRoot%\System32\notepad.exe",
                    64)).GetAwaiter().GetResult());
        });
    }

    private static AppIconRequest Request(AppItemKind itemKind, string target, int size) =>
        new()
        {
            ItemKind = itemKind,
            Icon = new AppIconDescriptor(),
            LaunchTarget = target,
            TargetPixelSize = size,
        };

    private static void AssertPngSignature(ReadOnlySpan<byte> bytes)
    {
        Assert.True(bytes.Length > 8);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8].ToArray());
    }

    private static string Describe(AppIconResult result) =>
        result.Failure is null
            ? "success without asset?"
            : $"{result.Failure.Kind}: {result.Failure.Message}";

    private static void RunProviderTest(Action<WindowsAppIconProvider> action)
    {
        var provider = new WindowsAppIconProvider();
        try
        {
            action(provider);
        }
        finally
        {
            provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
