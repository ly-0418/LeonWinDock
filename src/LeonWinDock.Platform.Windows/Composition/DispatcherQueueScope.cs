using Microsoft.UI.Dispatching;

namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>
/// 确保当前线程存在 DispatcherQueue：Composition 的 Compositor 要求
/// 创建线程已初始化 DispatcherQueue。若线程已有队列则直接复用，不再创建。
/// </summary>
internal sealed class DispatcherQueueScope : IDisposable
{
    private readonly DispatcherQueueController? _controller;
    private readonly DispatcherQueue _queue;
    private bool _disposed;

    private DispatcherQueueScope(DispatcherQueue queue, DispatcherQueueController? controller)
    {
        _queue = queue;
        _controller = controller;
    }

    internal DispatcherQueue Queue
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _queue;
        }
    }

    internal static DispatcherQueueScope Ensure()
    {
        var existing = DispatcherQueue.GetForCurrentThread();
        if (existing is not null)
        {
            return new DispatcherQueueScope(existing, null);
        }

        var controller = DispatcherQueueController.CreateOnCurrentThread();
        var queue = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("DispatcherQueue 创建失败。");
        return new DispatcherQueueScope(queue, controller);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_controller is not null)
        {
            // 队列关闭是异步操作，退出路径无需等待；未关闭的队列随线程结束回收。
            _ = _controller.ShutdownQueueAsync();
        }
    }
}
