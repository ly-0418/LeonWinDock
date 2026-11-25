using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Windowing;

/// <summary>
/// 原生窗口宿主：持有窗口类注册、窗口实例与消息循环，负责按顺序创建和释放。
/// 所有成员必须在创建它的线程上使用；本类不创建额外线程。
/// </summary>
public sealed class NativeWindowHost : IDisposable
{
    private readonly WindowClassRegistration _classRegistration;
    private readonly NativeWindow _window;
    private readonly MessageLoop _messageLoop;
    private bool _loopRunning;
    private bool _disposed;

    private NativeWindowHost(WindowClassRegistration classRegistration, NativeWindow window)
    {
        _classRegistration = classRegistration;
        _window = window;
        _messageLoop = new MessageLoop();
        _window.Closed += OnWindowClosed;
    }

    /// <summary>宿主的窗口实例。</summary>
    public NativeWindow Window => _window;

    /// <summary>创建窗口宿主。窗口创建后处于隐藏状态，由调用方决定何时显示。</summary>
    public static NativeWindowHost Create(WindowOptions? options = null)
    {
        var effectiveOptions = options ?? new WindowOptions();
        var classRegistration = WindowClassRegistration.Acquire(effectiveOptions.ClassName);
        try
        {
            var window = NativeWindow.Create(classRegistration, effectiveOptions);
            return new NativeWindowHost(classRegistration, window);
        }
        catch
        {
            classRegistration.Dispose();
            throw;
        }
    }

    /// <summary>显示窗口。</summary>
    public void Show() => _window.Show();

    /// <summary>运行消息循环，窗口关闭后返回。</summary>
    public int RunMessageLoop()
    {
        _window.ThrowIfWrongThread();
        _loopRunning = true;
        try
        {
            return _messageLoop.Run();
        }
        finally
        {
            _loopRunning = false;
        }
    }

    /// <summary>请求关闭窗口，可从任意线程调用。</summary>
    public bool RequestClose() => _window.RequestClose();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window.Closed -= OnWindowClosed;
        _window.ThrowIfWrongThread();
        _window.Dispose();
        _classRegistration.Dispose();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (_loopRunning)
        {
            NativeMethods.PostQuitMessage(0);
        }
    }
}
