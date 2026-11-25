using System.ComponentModel;
using System.Runtime.InteropServices;
using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Windowing;

/// <summary>
/// 阻塞式 Win32 消息循环。必须在拥有窗口的线程上运行；
/// 当前阶段不引入额外线程或异步调度，避免无意义的线程切换。
/// </summary>
public sealed class MessageLoop
{
    private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;
    private bool _running;

    /// <summary>运行消息循环，直到收到 WM_QUIT 或调用 Stop。</summary>
    public int Run()
    {
        ThrowIfWrongThread();
        if (_running)
        {
            throw new InvalidOperationException("同一消息循环实例不能重入运行。");
        }

        _running = true;
        try
        {
            while (true)
            {
                var result = NativeMethods.GetMessage(out var message, 0, 0, 0);
                if (result == 0)
                {
                    return 0;
                }

                if (result == -1)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "读取窗口消息失败。");
                }

                NativeMethods.TranslateMessage(ref message);
                NativeMethods.DispatchMessage(ref message);
            }
        }
        finally
        {
            _running = false;
        }
    }

    /// <summary>请求停止消息循环，只能在拥有线程上调用。</summary>
    public void Stop()
    {
        ThrowIfWrongThread();
        NativeMethods.PostQuitMessage(0);
    }

    private void ThrowIfWrongThread()
    {
        if (_ownerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"消息循环只能在创建线程（{_ownerThreadId}）上运行，当前线程为 {Environment.CurrentManagedThreadId}。");
        }
    }
}
