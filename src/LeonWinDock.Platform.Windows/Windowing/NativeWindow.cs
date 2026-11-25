using System.ComponentModel;
using System.Runtime.InteropServices;
using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Windowing;

/// <summary>窗口客户区尺寸。</summary>
public readonly struct WindowClientSize(int width, int height)
{
    public int Width { get; } = width;

    public int Height { get; } = height;
}

/// <summary>
/// 单个原生窗口的生命周期封装。窗口句柄只在拥有线程上使用，
/// 实例通过 GWLP_USERDATA 与 HWND 关联，不使用静态表保存句柄。
/// </summary>
public sealed class NativeWindow : IDisposable
{
    private readonly WindowClassRegistration _classRegistration;
    private nint _handle;
    private int _ownerThreadId = -1;
    private GCHandle _selfHandle;
    private bool _hasSelfHandle;
    private bool _closingRaised;

    private NativeWindow(WindowClassRegistration classRegistration)
    {
        _classRegistration = classRegistration;
    }

    /// <summary>窗口销毁后触发，仅在拥有线程上执行。</summary>
    public event EventHandler? Closed;

    /// <summary>
    /// 窗口消息拦截器：除关闭与销毁之外的消息，在默认处理之前先交给它。
    /// 返回 null 表示继续默认处理；返回其他值表示消息已被处理，并以此作为窗口过程的返回值。
    /// 只在拥有线程上调用；窗口销毁后自动清空。
    /// </summary>
    public Func<uint, nint, nint, nint?>? MessageInterceptor { get; set; }

    /// <summary>当前窗口句柄，窗口销毁后为 0。</summary>
    public nint Handle => _handle;

    /// <summary>窗口是否已创建且尚未销毁。</summary>
    public bool IsCreated => _handle != 0;

    /// <summary>窗口是否可见。</summary>
    public bool IsVisible => _handle != 0 && NativeMethods.IsWindowVisible(_handle);

    /// <summary>创建窗口的线程 ID。</summary>
    public int OwnerThreadId => _ownerThreadId;

    /// <summary>客户区尺寸，窗口未创建时返回 0。</summary>
    public WindowClientSize ClientSize
    {
        get
        {
            if (_handle == 0)
            {
                return default;
            }

            return NativeMethods.GetClientRect(_handle, out var rect)
                ? new WindowClientSize(rect.Right - rect.Left, rect.Bottom - rect.Top)
                : default;
        }
    }

    internal static NativeWindow Create(WindowClassRegistration classRegistration, WindowOptions options)
    {
        options.Validate();

        var window = new NativeWindow(classRegistration);
        var ownerThreadId = Environment.CurrentManagedThreadId;
        var selfHandle = GCHandle.Alloc(window);
        window._selfHandle = selfHandle;
        window._hasSelfHandle = true;

        var instance = NativeMethods.GetModuleHandle(null);
        if (instance == 0)
        {
            window.ReleaseSelfHandle();
            throw new Win32Exception(Marshal.GetLastWin32Error(), "获取模块句柄失败。");
        }

        var x = options.X ?? Win32Constants.CwUsedefault;
        var y = options.Y ?? Win32Constants.CwUsedefault;

        try
        {
            var handle = NativeMethods.CreateWindowEx(
                (uint)options.ExtendedStyle,
                classRegistration.ClassName,
                options.Title,
                (uint)options.Style,
                x,
                y,
                options.Width,
                options.Height,
                0,
                0,
                instance,
                GCHandle.ToIntPtr(selfHandle));

            if (handle == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "创建原生窗口失败。");
            }

            window._handle = handle;
            window._ownerThreadId = ownerThreadId;
            return window;
        }
        catch
        {
            window.ReleaseSelfHandle();
            throw;
        }
    }

    /// <summary>显示窗口。</summary>
    public void Show()
    {
        ThrowIfWrongThread();
        if (_handle == 0)
        {
            throw new InvalidOperationException("窗口已销毁，无法显示。");
        }

        NativeMethods.ShowWindow(_handle, Win32Constants.SwShow);
    }

    /// <summary>隐藏窗口。</summary>
    public void Hide()
    {
        ThrowIfWrongThread();
        if (_handle == 0)
        {
            return;
        }

        NativeMethods.ShowWindow(_handle, Win32Constants.SwHide);
    }

    /// <summary>设置窗口标题。</summary>
    public void SetTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        ThrowIfWrongThread();
        if (_handle == 0)
        {
            throw new InvalidOperationException("窗口已销毁，无法设置标题。");
        }

        NativeMethods.SetWindowText(_handle, title);
    }

    /// <summary>设置窗口位置与尺寸，不改变 Z 序也不激活窗口。</summary>
    public void SetBounds(int x, int y, int width, int height)
    {
        ThrowIfWrongThread();
        if (_handle == 0)
        {
            throw new InvalidOperationException("窗口已销毁，无法调整位置。");
        }

        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "窗口宽高必须为正数。");
        }

        NativeMethods.SetWindowPos(
            _handle,
            0,
            x,
            y,
            width,
            height,
            Win32Constants.SwpNoZOrder | Win32Constants.SwpNoActivate);
    }

    /// <summary>请求关闭窗口。可从任意线程调用，实际销毁在拥有线程的消息循环中完成。</summary>
    public bool RequestClose()
    {
        var handle = _handle;
        if (handle == 0)
        {
            return false;
        }

        return NativeMethods.PostMessage(handle, Win32Constants.WmClose, 0, 0);
    }

    /// <summary>在拥有线程上同步销毁窗口，可重复调用。</summary>
    public void Destroy()
    {
        ThrowIfWrongThread();
        if (_handle == 0)
        {
            return;
        }

        NativeMethods.DestroyWindow(_handle);
    }

    /// <summary>
    /// 登记鼠标离开跟踪：鼠标离开窗口后系统投递 WM_MOUSELEAVE。
    /// 跟踪在离开时自动结束，下一次收到鼠标移动消息后需要重新登记。返回 false 表示登记失败（常见于已登记或窗口已销毁）。
    /// </summary>
    public bool TrackMouseLeave()
    {
        ThrowIfWrongThread();
        if (_handle == 0)
        {
            return false;
        }

        var trackEvent = new TrackMouseEventStruct
        {
            CbSize = Marshal.SizeOf<TrackMouseEventStruct>(),
            DwFlags = Win32Constants.TmeLeave,
            HwndTrack = _handle,
        };

        return NativeMethods.TrackMouseEvent(ref trackEvent);
    }

    /// <summary>读取当前光标位置并换算为客户区物理像素坐标。</summary>
    public bool TryGetCursorPosition(out int x, out int y)
    {
        ThrowIfWrongThread();
        x = 0;
        y = 0;
        if (_handle == 0)
        {
            return false;
        }

        if (!NativeMethods.GetCursorPos(out var point))
        {
            return false;
        }

        if (!NativeMethods.ScreenToClient(_handle, ref point))
        {
            return false;
        }

        x = point.X;
        y = point.Y;
        return true;
    }

    public void Dispose()
    {
        if (_handle == 0)
        {
            return;
        }

        if (_ownerThreadId == Environment.CurrentManagedThreadId)
        {
            Destroy();
        }
        else
        {
            RequestClose();
        }
    }

    internal void ThrowIfWrongThread()
    {
        if (_ownerThreadId != -1 && _ownerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"窗口只能在创建线程（{_ownerThreadId}）上操作，当前线程为 {Environment.CurrentManagedThreadId}。");
        }
    }

    internal static nint WindowProc(nint hWnd, uint message, nint wParam, nint lParam)
    {
        if (message == Win32Constants.WmNcCreate)
        {
            var createStruct = Marshal.PtrToStructure<CreateStructW>(lParam);
            if (createStruct.LpCreateParams != 0)
            {
                var gcHandle = GCHandle.FromIntPtr(createStruct.LpCreateParams);
                if (gcHandle.Target is NativeWindow window)
                {
                    window._handle = hWnd;
                    window._ownerThreadId = Environment.CurrentManagedThreadId;
                    NativeMethods.SetWindowLongPtr(hWnd, Win32Constants.GwlUserData, createStruct.LpCreateParams);
                    return window.HandleMessage(hWnd, message, wParam, lParam);
                }
            }

            return NativeMethods.DefWindowProc(hWnd, message, wParam, lParam);
        }

        var userData = NativeMethods.GetWindowLongPtr(hWnd, Win32Constants.GwlUserData);
        if (userData != 0)
        {
            var gcHandle = GCHandle.FromIntPtr(userData);
            if (gcHandle.Target is NativeWindow window)
            {
                var result = window.HandleMessage(hWnd, message, wParam, lParam);
                if (message == Win32Constants.WmNcDestroy)
                {
                    window.ReleaseSelfHandle();
                }

                return result;
            }
        }

        return NativeMethods.DefWindowProc(hWnd, message, wParam, lParam);
    }

    private nint HandleMessage(nint hWnd, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case Win32Constants.WmClose:
                NativeMethods.DestroyWindow(hWnd);
                return 0;

            case Win32Constants.WmDestroy:
                if (!_closingRaised)
                {
                    _closingRaised = true;
                    _handle = 0;
                    Closed?.Invoke(this, EventArgs.Empty);
                    MessageInterceptor = null;
                }

                return 0;

            default:
                if (MessageInterceptor is { } interceptor)
                {
                    var intercepted = interceptor(message, wParam, lParam);
                    if (intercepted is not null)
                    {
                        return intercepted.Value;
                    }
                }

                return NativeMethods.DefWindowProc(hWnd, message, wParam, lParam);
        }
    }

    private void ReleaseSelfHandle()
    {
        if (_hasSelfHandle)
        {
            _hasSelfHandle = false;
            if (_selfHandle.IsAllocated)
            {
                _selfHandle.Free();
            }
        }
    }
}
