using System.Runtime.InteropServices;
using System.Threading.Channels;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// 固定数量的 STA 工作线程。所有 Shell/COM 调用都在这里完成；调用方只等待
/// 异步完成信号，不阻塞 UI 线程。
/// </summary>
internal sealed class StaIconWorkerPool : IAsyncDisposable
{
    private const int QueueCapacity = 64;
    private const uint CoinitApartmentThreaded = 0x2;

    private readonly Channel<WorkItem> _queue;
    private readonly Thread[] _threads;
    private readonly TaskCompletionSource _workersDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _lifetime = new();
    private int _remainingWorkers;
    private int _disposed;

    public StaIconWorkerPool(int workerCount, string threadNamePrefix)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(workerCount);

        _queue = Channel.CreateBounded<WorkItem>(
            new BoundedChannelOptions(QueueCapacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = false,
                SingleWriter = false,
                AllowSynchronousContinuations = false,
            });
        _threads = new Thread[workerCount];
        _remainingWorkers = workerCount;

        for (var index = 0; index < workerCount; index++)
        {
            var thread = new Thread(() => RunWorker())
            {
                IsBackground = true,
                Name = $"{threadNamePrefix}-{index + 1}",
            };
            thread.SetApartmentState(ApartmentState.STA);
            _threads[index] = thread;
            thread.Start();
        }
    }

    public async ValueTask EnqueueAsync(WorkItem item, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        await _queue.Writer.WriteAsync(item, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            await _workersDone.Task.ConfigureAwait(false);
            return;
        }

        _queue.Writer.TryComplete();
        await _workersDone.Task.ConfigureAwait(false);
        _lifetime.Dispose();
    }

    private void RunWorker()
    {
        var comInitialized = false;
        try
        {
            var hr = Native.CoInitializeEx(IntPtr.Zero, CoinitApartmentThreaded);
            comInitialized = hr >= 0;
            if (hr < 0 && hr != unchecked((int)0x80010106))
            {
                return;
            }

            while (true)
            {
                WorkItem item;
                try
                {
                    item = _queue.Reader.ReadAsync(_lifetime.Token).AsTask().GetAwaiter().GetResult();
                }
                catch (ChannelClosedException)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                var result = Execute(item);
                item.Completion.TrySetResult(result);
            }
        }
        finally
        {
            if (comInitialized)
            {
                Native.CoUninitialize();
            }

            if (Interlocked.Decrement(ref _remainingWorkers) == 0)
            {
                _workersDone.TrySetResult();
            }
        }
    }

    private static AppIconResult Execute(WorkItem item)
    {
        try
        {
            return item.Work();
        }
        catch (Exception exception)
        {
            return new AppIconResult
            {
                Failure = new AppIconFailure
                {
                    Kind = exception is IconSourceException source
                        ? source.Kind
                        : AppIconFailureKind.Unknown,
                    Message = exception.Message,
                },
            };
        }
    }

    internal sealed record WorkItem(
        Func<AppIconResult> Work,
        TaskCompletionSource<AppIconResult> Completion);

    private static class Native
    {
        [DllImport("ole32.dll", PreserveSig = true)]
        internal static extern int CoInitializeEx(IntPtr reserved, uint apartmentType);

        [DllImport("ole32.dll")]
        internal static extern void CoUninitialize();
    }
}
