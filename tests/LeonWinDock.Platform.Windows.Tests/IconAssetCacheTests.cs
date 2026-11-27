using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests;

public sealed class IconAssetCacheTests
{
    [Fact]
    public void LruEvictsOldestEntryAtEntryLimit()
    {
        var cache = new IconAssetCache();
        var keys = Enumerable.Range(0, 300)
            .Select(index => cache.CreateKey(Source(index), 64))
            .ToArray();

        for (var index = 0; index < 300; index++)
        {
            Assert.True(cache.SetAsset(keys[index], Asset(1)));
        }

        // 260..299 were inserted after the first 260; the earliest keys must be gone.
        Assert.False(cache.TryGetAsset(keys[0], out _));
        Assert.False(cache.TryGetAsset(keys[20], out _));
        Assert.True(cache.TryGetAsset(keys[299], out _));
    }

    [Fact]
    public void ByteBudgetEvictsOldEntries()
    {
        var cache = new IconAssetCache();
        var asset = Asset(1024 * 1024);
        for (var index = 0; index < 40; index++)
        {
            Assert.True(cache.SetAsset(cache.CreateKey(Source(index), 64), asset));
        }

        Assert.False(cache.TryGetAsset(cache.CreateKey(Source(0), 64), out _));
        Assert.True(cache.TryGetAsset(cache.CreateKey(Source(39), 64), out _));
    }

    [Fact]
    public void NegativeEntryIsReturnedAndInvalidatedWithEpoch()
    {
        var cache = new IconAssetCache();
        var key = cache.CreateKey(Source(1), 64);
        cache.SetFailure(key, new AppIconFailure
        {
            Kind = AppIconFailureKind.NoIcon,
            Message = "not found",
        });

        Assert.True(cache.TryGetFailure(key, out var failure));
        Assert.Equal(AppIconFailureKind.NoIcon, failure!.Kind);

        cache.Invalidate();
        Assert.False(cache.TryGetFailure(key, out _));
        Assert.NotEqual(key.Epoch, cache.Epoch);
    }

    [Fact]
    public void ConcurrentSetAndGetDoesNotThrowAndStaysBounded()
    {
        var cache = new IconAssetCache();
        Parallel.For(0, 1000, index =>
        {
            var key = cache.CreateKey(Source(index % 300), 64);
            if (index % 2 == 0)
            {
                cache.SetAsset(key, Asset(128));
            }
            else
            {
                cache.TryGetAsset(key, out _);
            }
        });

        Assert.InRange(cache.EntryCount, 1, 256);
        Assert.InRange(cache.CachedBytes, 0, 32L * 1024 * 1024);
    }

    private static IconSource Source(int index) =>
        new()
        {
            Kind = ResolvedIconKind.ShellItem,
            CanonicalReference = "source-" + index,
            SourceFingerprint = "fingerprint-" + index,
        };

    private static AppIconAsset Asset(int bytes) =>
        new()
        {
            EncodedImage = new byte[bytes],
            Format = AppIconImageFormat.Png,
            PixelWidth = 1,
            PixelHeight = 1,
        };
}
