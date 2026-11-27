using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

internal sealed record IconCacheKey(
    ResolvedIconKind Kind,
    string CanonicalReference,
    int IconIndex,
    int TargetPixelSize,
    string SourceFingerprint,
    long Epoch);

/// <summary>
/// 只缓存“已解析 PNG”的线程安全 LRU。成功 32 MiB/256 条；负缓存 30 秒/64 条。
/// 不缓存 UI 对象、WIC 对象或 Composition 对象。
/// </summary>
internal sealed class IconAssetCache
{
    private const long MaxBytes = 32L * 1024 * 1024;
    private const int MaxEntries = 256;
    private const int MaxNegativeEntries = 64;
    private static readonly TimeSpan NegativeLifetime = TimeSpan.FromSeconds(30);

    private readonly object _sync = new();
    private readonly Dictionary<IconCacheKey, LinkedListNode<Entry>> _entries = [];
    private readonly LinkedList<Entry> _lru = [];
    private readonly Dictionary<IconCacheKey, NegativeEntry> _negative = [];
    private long _bytes;
    private long _epoch;

    public long Epoch => Volatile.Read(ref _epoch);

    internal int EntryCount
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count;
            }
        }
    }

    internal long CachedBytes
    {
        get
        {
            lock (_sync)
            {
                return _bytes;
            }
        }
    }

    public IconCacheKey CreateKey(IconSource source, int targetPixelSize) =>
        new(
            source.Kind,
            source.CanonicalReference,
            source.IconIndex,
            targetPixelSize,
            source.SourceFingerprint,
            Epoch);

    public bool TryGetAsset(IconCacheKey key, out AppIconAsset? asset)
    {
        lock (_sync)
        {
            if (!_entries.TryGetValue(key, out var node))
            {
                asset = null;
                return false;
            }

            _lru.Remove(node);
            _lru.AddFirst(node);
            asset = node.Value.Asset;
            return true;
        }
    }

    public bool TryGetFailure(IconCacheKey key, out AppIconFailure? failure)
    {
        lock (_sync)
        {
            if (!_negative.TryGetValue(key, out var entry))
            {
                failure = null;
                return false;
            }

            if (entry.ExpiresAtUtc > DateTime.UtcNow)
            {
                failure = entry.Failure;
                return true;
            }

            _negative.Remove(key);
            failure = null;
            return false;
        }
    }

    public bool SetAsset(IconCacheKey key, AppIconAsset asset)
    {
        if (key.Epoch != Epoch)
        {
            return false;
        }

        var bytes = asset.EncodedImage.Length;
        if (bytes <= 0 || bytes > MaxBytes)
        {
            return false;
        }

        lock (_sync)
        {
            if (key.Epoch != Epoch)
            {
                return false;
            }

            if (_entries.TryGetValue(key, out var existing))
            {
                _lru.Remove(existing);
                _entries.Remove(key);
                _bytes -= existing.Value.Bytes;
            }

            var node = new LinkedListNode<Entry>(new Entry(key, asset, bytes));
            _lru.AddFirst(node);
            _entries[key] = node;
            _bytes += bytes;

            while (_entries.Count > MaxEntries || _bytes > MaxBytes)
            {
                var last = _lru.Last;
                if (last is null)
                {
                    break;
                }

                _lru.RemoveLast();
                _entries.Remove(last.Value.Key);
                _bytes -= last.Value.Bytes;
            }

            _negative.Remove(key);
            return true;
        }
    }

    public void SetFailure(IconCacheKey key, AppIconFailure failure)
    {
        if (key.Epoch != Epoch)
        {
            return;
        }

        lock (_sync)
        {
            if (key.Epoch != Epoch)
            {
                return;
            }

            var now = DateTime.UtcNow;
            foreach (var staleKey in _negative
                         .Where(pair => pair.Value.ExpiresAtUtc <= now)
                         .Select(pair => pair.Key)
                         .ToArray())
            {
                _negative.Remove(staleKey);
            }

            while (_negative.Count >= MaxNegativeEntries)
            {
                var oldest = _negative.MinBy(pair => pair.Value.ExpiresAtUtc);
                if (oldest.Key.Equals(default(IconCacheKey)))
                {
                    break;
                }

                _negative.Remove(oldest.Key);
            }

            _negative[key] = new NegativeEntry(failure, now + NegativeLifetime);
        }
    }

    /// <summary>同步失效当前 epoch；不等待正在提取的请求。</summary>
    public void Invalidate()
    {
        Interlocked.Increment(ref _epoch);
        lock (_sync)
        {
            _entries.Clear();
            _lru.Clear();
            _negative.Clear();
            _bytes = 0;
        }
    }

    private sealed record Entry(IconCacheKey Key, AppIconAsset Asset, int Bytes);

    private sealed record NegativeEntry(AppIconFailure Failure, DateTime ExpiresAtUtc);
}
