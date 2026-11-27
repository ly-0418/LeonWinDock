using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// 路线 B 的 Windows 图标提供器：解析 Shell/WIC 来源，统一输出正方形 PNG。
/// cache 只保存 PNG；并发相同请求共享一次 STA 提取。
/// </summary>
public sealed class WindowsAppIconProvider : IAppIconProvider, IAsyncDisposable
{
    private readonly StaIconWorkerPool _workers;
    private readonly IconAssetCache _cache = new();
    private readonly object _inflightLock = new();
    private readonly Dictionary<RequestKey, Task<AppIconResult>> _inflight = [];
    private long _extractionCount;
    private int _disposed;

    public WindowsAppIconProvider()
    {
        _workers = new StaIconWorkerPool(2, "LeonWinDock.IconProvider");
    }

    public async Task<AppIconResult> GetIconAsync(
        AppIconRequest request,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var validationFailure = AppIconRequestValidator.ValidateRequest(request);
        if (validationFailure is not null)
        {
            return new AppIconResult { Failure = validationFailure };
        }

        var key = RequestKey.Create(request);
        Task<AppIconResult> workTask;
        lock (_inflightLock)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            if (!_inflight.TryGetValue(key, out workTask!))
            {
                workTask = RunRequestAsync(request);
                _inflight[key] = workTask;
                _ = workTask.ContinueWith(
                    static (completed, state) =>
                    {
                        var cleanup = (InflightCleanup)state!;
                        cleanup.Provider.RemoveInflight(cleanup.Key, completed);
                    },
                    new InflightCleanup(this, key),
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }

        return await workTask.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>同步失效缓存；不阻塞正在进行的 STA 提取。</summary>
    public void InvalidateIconCache()
    {
        _cache.Invalidate();
        lock (_inflightLock)
        {
            _inflight.Clear();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _workers.DisposeAsync().ConfigureAwait(false);
        _cache.Invalidate();
        lock (_inflightLock)
        {
            _inflight.Clear();
        }
    }

    internal long ExtractionCount => Interlocked.Read(ref _extractionCount);

    private async Task<AppIconResult> RunRequestAsync(AppIconRequest request)
    {
        var completion = new TaskCompletionSource<AppIconResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var item = new StaIconWorkerPool.WorkItem(
            () => Extract(request),
            completion);

        try
        {
            // 队列满时异步等待空位；shared task 不绑定首个调用方的取消令牌。
            await _workers.EnqueueAsync(item, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            return Failure(AppIconFailureKind.Unknown, exception.Message, exception.HResult);
        }

        return await completion.Task.ConfigureAwait(false);
    }

    private AppIconResult Extract(AppIconRequest request)
    {
        IconCacheKey? cacheKey = null;
        try
        {
            var source = IconSourceResolver.Resolve(request);
            cacheKey = _cache.CreateKey(source, request.TargetPixelSize);
            if (_cache.TryGetAsset(cacheKey!, out var cachedAsset))
            {
                return new AppIconResult { Asset = cachedAsset };
            }

            if (_cache.TryGetFailure(cacheKey!, out var cachedFailure))
            {
                return new AppIconResult { Failure = cachedFailure };
            }

            Interlocked.Increment(ref _extractionCount);
            var png = IconExtraction.ExtractPng(source, request.TargetPixelSize);
            var asset = new AppIconAsset
            {
                EncodedImage = png,
                Format = AppIconImageFormat.Png,
                PixelWidth = request.TargetPixelSize,
                PixelHeight = request.TargetPixelSize,
            };

            var result = new AppIconResult { Asset = asset };
            if (AppIconRequestValidator.ValidateResult(result) is not null)
            {
                return Failure(AppIconFailureKind.DecodeFailed, "生成的 PNG 资产未通过自检。", 0);
            }

            _cache.SetAsset(cacheKey!, asset);
            return result;
        }
        catch (IconSourceException exception)
        {
            var failure = Failure(exception.Kind, exception.Message, exception.HResult);
            if (cacheKey is not null)
            {
                _cache.SetFailure(cacheKey!, failure.Failure!);
            }

            return failure;
        }
        catch (UnauthorizedAccessException exception)
        {
            var failure = Failure(AppIconFailureKind.AccessDenied, exception.Message, exception.HResult);
            if (cacheKey is not null)
            {
                _cache.SetFailure(cacheKey!, failure.Failure!);
            }

            return failure;
        }
        catch (System.Runtime.InteropServices.COMException exception)
        {
            var failure = Failure(WicInterop.MapHResult(exception.HResult), exception.Message, exception.HResult);
            if (cacheKey is not null)
            {
                _cache.SetFailure(cacheKey!, failure.Failure!);
            }

            return failure;
        }
        catch (IOException exception)
        {
            var failure = Failure(AppIconFailureKind.SourceNotFound, exception.Message, exception.HResult);
            if (cacheKey is not null)
            {
                _cache.SetFailure(cacheKey!, failure.Failure!);
            }

            return failure;
        }
        catch (Exception exception)
        {
            return Failure(AppIconFailureKind.Unknown, exception.Message, exception.HResult);
        }
    }

    private static AppIconResult Failure(AppIconFailureKind kind, string message, int hresult) =>
        new()
        {
            Failure = new AppIconFailure
            {
                Kind = kind,
                Message = hresult == 0 ? message : $"{message} (HRESULT=0x{hresult:X8})",
            },
        };

    private void RemoveInflight(RequestKey key, Task<AppIconResult> task)
    {
        lock (_inflightLock)
        {
            if (_inflight.TryGetValue(key, out var current) && ReferenceEquals(current, task))
            {
                _inflight.Remove(key);
            }
        }
    }

    private readonly record struct RequestKey(
        AppItemKind ItemKind,
        AppIconSourceKind IconKind,
        string Reference,
        string LaunchTarget,
        int TargetPixelSize)
    {
        public static RequestKey Create(AppIconRequest request) =>
            new(
                request.ItemKind,
                request.Icon.Kind,
                request.Icon.Reference?.Trim().ToLowerInvariant() ?? string.Empty,
                request.LaunchTarget.Trim().ToLowerInvariant(),
                request.TargetPixelSize);
    }

    private sealed record InflightCleanup(WindowsAppIconProvider Provider, RequestKey Key);
}
