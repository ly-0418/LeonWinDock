using System.ComponentModel;
using System.Runtime.InteropServices;
using LeonWinDock.Platform.Windows.Display;
using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Windowing;

/// <summary>窗口客户区尺寸。</summary>
public readonly struct WindowClientSize(int width, int height)
{
    public int Width { get; } = width;

    public int Height { get; } = height;
}

/// <summary>WM_DPICHANGED 的参数：新 DPI 与系统建议的窗口矩形（物理像素）。</summary>
public sealed class DpiChangedEventArgs(uint dpi, NativeRect suggestedBounds) : EventArgs
{
    /// <summary>窗口所在显示器的新 DPI（96 表示 100%）。</summary>
    public uint Dpi { get; } = dpi;

    /// <summary>系统建议的窗口位置与尺寸，物理像素。</summary>
    public NativeRect SuggestedBounds { get; } = suggestedBounds;
}

/// <summary>诊断消息的观测阶段：进入窗口过程时与处理完成后。</summary>
public enum WindowMessageTracePhase
{
    Received = 0,
    Handled = 1,
}

/// <summary>
/// 诊断用窗口消息观测：只在显式订阅时触发，不改变消息处理结果。
/// 用于区分“系统消息未到达窗口过程”和“到达后未被业务路径处理”。
/// </summary>
public sealed class WindowMessageTraceEventArgs(
    uint message,
    nint wParam,
    nint lParam,
    uint dpi,
    WindowMessageTracePhase phase) : EventArgs
{
    public uint Message { get; } = message;

    public nint WParam { get; } = wParam;

    public nint LParam { get; } = lParam;

    /// <summary>观测时 <c>GetDpiForWindow</c> 的返回值。</summary>
    public uint Dpi { get; } = dpi;

    public WindowMessageTracePhase Phase { get; } = phase;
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
    private nint _previousWndProc;
    private bool _dpiMessageFilterInstalled;
    private bool _dpiMessageFilterDesired;
    private bool _handlingFilteredDpi;
    private nint _dpiHook;
    private uint _lastMonitorDpi;
    private uint _lastReportedDpi;
    private static readonly WindowProcCallback DpiFilterThunk = DpiFilterWindowProc;
    private static readonly nint DpiFilterPointer = Marshal.GetFunctionPointerForDelegate(DpiFilterThunk);
    private static readonly NativeMethods.HookProc DpiHookThunk = DpiHookProc;

    private NativeWindow(WindowClassRegistration classRegistration)
    {
        _classRegistration = classRegistration;
    }

    /// <summary>窗口销毁后触发，仅在拥有线程上执行。</summary>
    public event EventHandler? Closed;

    /// <summary>窗口收到 WM_DPICHANGED 时触发，仅在拥有线程上执行。</summary>
    public event EventHandler<DpiChangedEventArgs>? DpiChanged;

    /// <summary>
    /// 诊断消息观测：仅在 <see cref="WindowMessageTraceEventArgs"/> 关注的 DPI/显示变化消息上触发。
    /// 默认无订阅者；订阅者不得改变消息处理结果。
    /// </summary>
    public event EventHandler<WindowMessageTraceEventArgs>? MessageTrace;

    /// <summary>
    /// 窗口消息拦截器：除关闭与销毁之外的消息，在默认处理之前先交给它。
    /// 返回 null 表示继续默认处理；返回其他值表示消息已被处理，并以此作为窗口过程的返回值。
    /// 只在拥有线程上调用；窗口销毁后自动清空。
    /// </summary>
    public Func<uint, nint, nint, nint?>? MessageInterceptor { get; set; }

    /// <summary>当前 DPI 消息接管方式，诊断用：CallWndProcHook / WndProc / None。</summary>
    public string DpiFilterMode => _dpiHook != 0
        ? "CallWndProcHook"
        : _dpiMessageFilterInstalled ? "WndProc" : "None";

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
            window._lastMonitorDpi = DisplayMetrics.GetForWindow(handle).Dpi;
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

    /// <summary>
    /// 设置窗口可见与命中区域。窗口区域之外的像素既不可见也不接收鼠标，用于把透明悬停余量
    /// 从窗口命中范围中排除，同时保留条体与 hover 冒出部分的正常绘制和输入。
    /// 坐标是相对窗口客户区的物理像素；成功返回后区域由系统拥有，调用方不再持有 GDI 区域。
    /// </summary>
    /// <param name="baseRegion">条体基础区域，通常是圆角矩形。</param>
    /// <param name="cornerRadiusPixels">基础区域圆角半径，物理像素；0 表示矩形。</param>
    /// <param name="additionalRegions">需要并入的额外矩形，例如 hover 冒出条体的部分。</param>
    public bool SetWindowRegion(
        NativeRect baseRegion,
        int cornerRadiusPixels,
        IReadOnlyList<NativeRect>? additionalRegions = null)
    {
        ThrowIfWrongThread();
        if (_handle == 0)
        {
            throw new InvalidOperationException("窗口已销毁，无法设置窗口区域。");
        }

        if (baseRegion.Right <= baseRegion.Left || baseRegion.Bottom <= baseRegion.Top)
        {
            return false;
        }

        var radius = Math.Max(0, cornerRadiusPixels);
        var combined = radius > 0
            ? NativeMethods.CreateRoundRectRgn(
                baseRegion.Left,
                baseRegion.Top,
                baseRegion.Right,
                baseRegion.Bottom,
                radius * 2,
                radius * 2)
            : NativeMethods.CreateRectRgn(
                baseRegion.Left,
                baseRegion.Top,
                baseRegion.Right,
                baseRegion.Bottom);
        if (combined == 0)
        {
            return false;
        }

        if (additionalRegions is not null)
        {
            foreach (var region in additionalRegions)
            {
                if (region.Right <= region.Left || region.Bottom <= region.Top)
                {
                    continue;
                }

                var extra = NativeMethods.CreateRectRgn(region.Left, region.Top, region.Right, region.Bottom);
                if (extra == 0)
                {
                    NativeMethods.DeleteObject(combined);
                    return false;
                }

                var result = NativeMethods.CombineRgn(combined, combined, extra, Win32Constants.RgnOr);
                NativeMethods.DeleteObject(extra);
                if (result == 0)
                {
                    NativeMethods.DeleteObject(combined);
                    return false;
                }
            }
        }

        if (!NativeMethods.SetWindowRgn(_handle, combined, true))
        {
            NativeMethods.DeleteObject(combined);
            return false;
        }

        // 成功后区域归系统所有，不能再 DeleteObject。
        return true;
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

        RestoreDpiMessageFilter();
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
        if (message == Win32Constants.WmSettingChange)
        {
            // App SDK 可能在 Show/首次绘制之后才安装自己的窗口子类；系统在 WM_DPICHANGED 前
            // 会先发 WM_SETTINGCHANGE。这里重装一次过滤器，确保下一条 DPI 消息由我们先行接收。
            EnsureDpiMessageFilter();
        }

        if (message is Win32Constants.WmSettingChange or Win32Constants.WmDisplayChange)
        {
            // 实测 App SDK 顶层窗口在真实缩放切换时只收到 SETTINGCHANGE/DISPLAYCHANGE，
            // 没有收到 WM_DPICHANGED；用显示器有效 DPI 作为兜底触发源。
            TryRaiseDpiFromMonitor(hWnd);
        }

        if (IsTraceableMessage(message))
        {
            TraceMessage(hWnd, message, wParam, lParam, WindowMessageTracePhase.Received);
        }

        switch (message)
        {
            case Win32Constants.WmClose:
                NativeMethods.DestroyWindow(hWnd);
                return 0;

            case Win32Constants.WmDestroy:
                if (!_closingRaised)
                {
                    _closingRaised = true;
                    RestoreDpiMessageFilter();
                    _dpiMessageFilterDesired = false;
                    _handle = 0;
                    Closed?.Invoke(this, EventArgs.Empty);
                    MessageInterceptor = null;
                    DpiChanged = null;
                    MessageTrace = null;
                }

                return 0;

            case Win32Constants.WmDpiChanged:
                var dpi = (uint)((long)wParam & 0xFFFF);
                if (dpi == 0 || dpi == _lastReportedDpi)
                {
                    TraceMessage(hWnd, message, wParam, lParam, WindowMessageTracePhase.Handled);
                    return 0;
                }

                _lastReportedDpi = dpi;
                _lastMonitorDpi = dpi;
                var suggestedBounds = lParam != 0
                    ? Marshal.PtrToStructure<NativeRect>(lParam)
                    : default;
                DpiChanged?.Invoke(this, new DpiChangedEventArgs(dpi, suggestedBounds));
                TraceMessage(hWnd, message, wParam, lParam, WindowMessageTracePhase.Handled);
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

    private static bool IsTraceableMessage(uint message)
        => message is Win32Constants.WmDpiChanged
            or Win32Constants.WmDpiChangedBeforeParent
            or Win32Constants.WmDpiChangedAfterParent
            or Win32Constants.WmDisplayChange
            or Win32Constants.WmSettingChange;

    private void TraceMessage(
        nint hWnd,
        uint message,
        nint wParam,
        nint lParam,
        WindowMessageTracePhase phase)
    {
        if (MessageTrace is not { } observers)
        {
            return;
        }

        observers(this, new WindowMessageTraceEventArgs(
            message,
            wParam,
            lParam,
            NativeMethods.GetDpiForWindow(hWnd),
            phase));
    }

    /// <summary>
    /// 安装 DPI 消息过滤器。Windows App SDK 的桌面桥接层会在窗口创建后替换/子类化窗口过程，
    /// 并在真实 DPI 变化时截获顶层 WM_DPICHANGED，导致窗口自己的过程收不到消息。
    /// 本过滤器安装在桥接层之后，先接收 WM_DPICHANGED，直接驱动 DpiChanged；
    /// 其他消息原样转发给安装前的窗口过程。
    /// </summary>
    /// <returns>是否成功安装；窗口未创建、非拥有线程或取不到原过程时返回 false。</returns>
    public bool InstallDpiMessageFilter()
    {
        ThrowIfWrongThread();
        if (_handle == 0)
        {
            throw new InvalidOperationException("窗口尚未创建，无法安装 DPI 消息过滤器。");
        }

        _dpiMessageFilterDesired = true;

        // WH_CALLWNDPROC 在窗口过程之前运行，能绕过 App SDK 在消息链中安装的子类/拦截。
        // 若钩子安装成功，就使用钩子；否则回退到 GWLP_WNDPROC 过滤器。
        if (InstallDpiHook())
        {
            RestoreWndProcFilter();
            return true;
        }

        return InstallOrRefreshDpiMessageFilter();
    }

    private bool InstallDpiHook()
    {
        if (_dpiHook != 0)
        {
            return true;
        }

        var module = NativeMethods.GetModuleHandle(null);
        if (module == 0)
        {
            return false;
        }

        _dpiHook = NativeMethods.SetWindowsHookEx(
            Win32Constants.WhCallWndProc,
            DpiHookThunk,
            module,
            NativeMethods.GetCurrentThreadId());
        return _dpiHook != 0;
    }

    private void UninstallDpiHook()
    {
        var hook = _dpiHook;
        _dpiHook = 0;
        if (hook != 0)
        {
            NativeMethods.UnhookWindowsHookEx(hook);
        }
    }

    private bool InstallOrRefreshDpiMessageFilter()
    {
        var current = NativeMethods.GetWindowLongPtr(_handle, Win32Constants.GwlWndProc);
        if (current == 0)
        {
            return false;
        }

        if (current == DpiFilterPointer)
        {
            _dpiMessageFilterInstalled = true;
            return true;
        }

        // SDK 可能在 Attach/Resize/Show 之后再次替换窗口过程；以当前过程为新的下游过程，
        // 保证过滤器始终位于桥接层之上。
        _previousWndProc = current;
        var replaced = NativeMethods.SetWindowLongPtr(
            _handle,
            Win32Constants.GwlWndProc,
            DpiFilterPointer);
        if (replaced == 0)
        {
            _dpiMessageFilterInstalled = false;
            return false;
        }

        _dpiMessageFilterInstalled = true;
        return true;
    }

    private void EnsureDpiMessageFilter()
    {
        if (!_dpiMessageFilterDesired || _handle == 0)
        {
            return;
        }

        if (_dpiHook == 0)
        {
            InstallOrRefreshDpiMessageFilter();
        }
    }

    private void RestoreDpiMessageFilter()
    {
        UninstallDpiHook();
        RestoreWndProcFilter();
    }

    private void RestoreWndProcFilter()
    {
        if (!_dpiMessageFilterInstalled || _handle == 0)
        {
            return;
        }

        var previous = _previousWndProc;
        _dpiMessageFilterInstalled = false;
        _previousWndProc = 0;
        NativeMethods.SetWindowLongPtr(_handle, Win32Constants.GwlWndProc, previous);
    }

    private static nint DpiFilterWindowProc(nint hWnd, uint message, nint wParam, nint lParam)
    {
        var userData = NativeMethods.GetWindowLongPtr(hWnd, Win32Constants.GwlUserData);
        if (userData != 0)
        {
            var gcHandle = GCHandle.FromIntPtr(userData);
            if (gcHandle.Target is NativeWindow window)
            {
                if (message == Win32Constants.WmDpiChanged && window._dpiMessageFilterInstalled)
                {
                    window.HandleFilteredDpiMessage(hWnd, wParam, lParam);
                    return 0;
                }

                if (window._previousWndProc != 0)
                {
                    return NativeMethods.CallWindowProc(
                        window._previousWndProc,
                        hWnd,
                        message,
                        wParam,
                        lParam);
                }

                return window.HandleMessage(hWnd, message, wParam, lParam);
            }
        }

        return NativeMethods.DefWindowProc(hWnd, message, wParam, lParam);
    }

    private static nint DpiHookProc(int nCode, nint wParam, nint lParam)
    {
        nint hook = 0;
        if (nCode >= 0 && lParam != 0)
        {
            var cwp = Marshal.PtrToStructure<CallWndProcStruct>(lParam);
            if (cwp.Message == Win32Constants.WmDpiChanged && cwp.Hwnd != 0)
            {
                var userData = NativeMethods.GetWindowLongPtr(cwp.Hwnd, Win32Constants.GwlUserData);
                if (userData != 0)
                {
                    var gcHandle = GCHandle.FromIntPtr(userData);
                    if (gcHandle.Target is NativeWindow window && window._dpiMessageFilterDesired)
                    {
                        hook = window._dpiHook;
                        window.HandleFilteredDpiMessage(cwp.Hwnd, cwp.WParam, cwp.LParam);
                    }
                }
            }
        }

        return NativeMethods.CallNextHookEx(hook, nCode, wParam, lParam);
    }

    private void TryRaiseDpiFromMonitor(nint hWnd)
    {
        if (!_dpiMessageFilterDesired || hWnd == 0)
        {
            return;
        }

        var monitorDpi = DisplayMetrics.GetForWindow(hWnd).Dpi;
        if (monitorDpi == 0 || monitorDpi == _lastMonitorDpi)
        {
            return;
        }

        _lastMonitorDpi = monitorDpi;
        HandleFilteredDpiMessage(hWnd, (nint)monitorDpi, 0);
    }

    private void HandleFilteredDpiMessage(nint hWnd, nint wParam, nint lParam)
    {
        if (_handlingFilteredDpi)
        {
            return;
        }

        _handlingFilteredDpi = true;
        try
        {
            TraceMessage(hWnd, Win32Constants.WmDpiChanged, wParam, lParam, WindowMessageTracePhase.Received);
            var dpi = (uint)((long)wParam & 0xFFFF);
            if (dpi == 0 || dpi == _lastReportedDpi)
            {
                return;
            }

            _lastReportedDpi = dpi;
            _lastMonitorDpi = dpi;
            var suggestedBounds = lParam != 0
                ? Marshal.PtrToStructure<NativeRect>(lParam)
                : default;
            DpiChanged?.Invoke(this, new DpiChangedEventArgs(dpi, suggestedBounds));
            TraceMessage(hWnd, Win32Constants.WmDpiChanged, wParam, lParam, WindowMessageTracePhase.Handled);
        }
        finally
        {
            _handlingFilteredDpi = false;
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
