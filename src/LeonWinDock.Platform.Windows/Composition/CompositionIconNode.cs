using System.Runtime.InteropServices;
using LeonWinDock.Platform.Windows.Apps;
using Microsoft.UI.Composition;

namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>
/// 单个图标的最小 Composition 节点。拥有 SpriteVisual、surface brush 与
/// drawing surface；不把 Visual/brush 暴露给 Dock。
/// 绘制会话用 <see cref="BeginDraw"/> / <see cref="EndDraw"/> 控制；绘制中 Dispose
/// 只设置 pending，待 EndDraw 释放临时 context 后再释放节点资源。
/// </summary>
public sealed class CompositionIconNode : IDisposable
{
    private readonly CompositionVisualNode _wrapper;
    private readonly SpriteVisual _sprite;
    private readonly CompositionSurfaceBrush _brush;
    private readonly CompositionDrawingSurface _surface;
    private readonly int _ownerThreadId;
    private readonly Action? _onDisposed;
    private IntPtr _drawContext;
    private IntPtr _surfaceInterop;
    private float _displaySizeDip;
    private bool _drawSessionActive;
    private bool _drawSucceeded;
    private bool _disposePending;
    private bool _disposed;
    private bool _isReady;
    private float _opacity;

    /// <summary>仅供集成测试：强制 EndDraw 返回指定失败 HRESULT，用于覆盖 pending Dispose 路径。</summary>
    internal int? EndDrawFailureHResultForTest { get; set; }

    internal CompositionIconNode(
        CompositionVisualNode wrapper,
        SpriteVisual sprite,
        CompositionSurfaceBrush brush,
        CompositionDrawingSurface surface,
        int ownerThreadId,
        int pixelWidth,
        int pixelHeight,
        float displaySizeDip,
        Action? onDisposed)
    {
        _wrapper = wrapper;
        _sprite = sprite;
        _brush = brush;
        _surface = surface;
        _ownerThreadId = ownerThreadId;
        _onDisposed = onDisposed;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        _displaySizeDip = displaySizeDip;
    }

    public int PixelWidth { get; }

    public int PixelHeight { get; }

    public float DisplaySizeDip => _displaySizeDip;

    public bool IsReady => _isReady;

    public bool IsDisposed => _disposed;

    public float Opacity => _opacity;

    /// <summary>把节点挂到父容器；重复挂载会由父容器拒绝。</summary>
    public void AttachTo(CompositionVisualNode parent)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (_disposePending)
        {
            throw new InvalidOperationException("图标节点已请求释放，不能再挂载。");
        }

        parent.AddChild(_wrapper);
    }

    /// <summary>更新 DIP 尺寸，surface 像素尺寸不变。</summary>
    public void SetDisplaySizeDip(float sizeDip)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (_disposePending)
        {
            throw new InvalidOperationException("图标节点已请求释放，不能再修改尺寸。");
        }

        if (!float.IsFinite(sizeDip) || sizeDip <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeDip), "DIP 尺寸必须是有限正数。");
        }

        _wrapper.SetBounds(0f, 0f, sizeDip, sizeDip);
        _displaySizeDip = sizeDip;
    }

    /// <summary>设置图标显隐；初始 opacity 为 0，Ready 后由 Dock 切换为 1。</summary>
    public void SetOpacity(float opacity)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (opacity is < 0f or > 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), "透明度必须介于 0 与 1 之间。");
        }

        _wrapper.SetOpacity(opacity);
        _opacity = opacity;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        ThrowIfWrongThread();
        if (_drawSessionActive)
        {
            _disposePending = true;
            return;
        }

        DisposeCore();
    }

    /// <summary>开始一次绘制会话；同一节点同时只允许一个会话。</summary>
    internal void BeginDraw()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_disposePending)
        {
            throw new InvalidOperationException("图标节点已请求释放，不能再开始绘制。");
        }

        if (_drawSessionActive)
        {
            throw new InvalidOperationException("图标节点已经有一个活动的绘制会话。");
        }

        ThrowIfWrongThread();
        var surfaceUnknown = Marshal.GetIUnknownForObject(_surface);
        var iidSurfaceInterop = new Guid("2D6355C2-AD57-4EAE-92E4-4C3EFF65D578");
        var hr = Marshal.QueryInterface(surfaceUnknown, in iidSurfaceInterop, out _surfaceInterop);
        Marshal.Release(surfaceUnknown);
        if (hr < 0)
        {
            ThrowForHResult(hr, "QueryInterface ICompositionDrawingSurfaceInterop");
        }

        var iidD2DContext = new Guid("e8f7fe7a-191c-466d-ad95-975678bda998");
        try
        {
            var beginDraw = RawCom.GetMethod<CompositionDelegates.BeginDrawDelegate>(_surfaceInterop, 3);
            hr = beginDraw(_surfaceInterop, IntPtr.Zero, ref iidD2DContext, out _drawContext, out _);
            if (hr < 0)
            {
                ThrowForHResult(hr, "ICompositionDrawingSurfaceInterop.BeginDraw");
            }

            _drawSessionActive = true;
            _drawSucceeded = false;
            _isReady = false;
        }
        catch
        {
            ReleaseDrawInterop();
            throw;
        }
    }

    /// <summary>在当前绘制会话中绘制 PNG；失败时由调用方保证 EndDraw。</summary>
    internal void Draw(WicDecodedImage image, int pixelWidth, int pixelHeight)
    {
        if (!_drawSessionActive || _drawContext == IntPtr.Zero)
        {
            throw new InvalidOperationException("没有活动的图标绘制会话。");
        }

        var clear = RawCom.GetMethod<CompositionDelegates.ClearDelegate>(_drawContext, 47);
        var setDpi = RawCom.GetMethod<CompositionDelegates.SetDpiDelegate>(_drawContext, 51);
        var createBitmap = RawCom.GetMethod<CompositionDelegates.CreateBitmapFromWicBitmapDelegate>(_drawContext, 5);
        var drawBitmap = RawCom.GetMethod<CompositionDelegates.DrawBitmapDelegate>(_drawContext, 26);

        var transparent = new CompositionDelegates.D2DColorF(0f, 0f, 0f, 0f);
        clear(_drawContext, ref transparent);
        setDpi(_drawContext, 96f, 96f);

        var hr = createBitmap(_drawContext, image.SourcePointer, IntPtr.Zero, out var bitmap);
        if (hr < 0)
        {
            ThrowForHResult(hr, "ID2D1RenderTarget.CreateBitmapFromWicBitmap");
        }

        try
        {
            var destination = new CompositionDelegates.D2DRectF(0f, 0f, pixelWidth, pixelHeight);
            drawBitmap(_drawContext, bitmap, ref destination, 1f, 1, IntPtr.Zero);
        }
        finally
        {
            Marshal.Release(bitmap);
        }

        _drawSucceeded = true;
    }

    /// <summary>结束绘制会话；EndDraw 总在 finally 中执行，pending Dispose 在此完成。</summary>
    internal void EndDraw()
    {
        if (!_drawSessionActive)
        {
            throw new InvalidOperationException("没有活动的图标绘制会话。");
        }

        var hr = 0;
        try
        {
            var endDraw = RawCom.GetMethod<CompositionDelegates.EndDrawDelegate>(_surfaceInterop, 4);
            hr = endDraw(_surfaceInterop);
            if (EndDrawFailureHResultForTest is int forcedHResult)
            {
                hr = forcedHResult;
            }
        }
        finally
        {
            ReleaseDrawInterop();
            _drawSessionActive = false;
        }

        var shouldDispose = _disposePending;
        if (shouldDispose)
        {
            DisposeCore();
        }

        if (hr < 0)
        {
            ThrowForHResult(hr, "ICompositionDrawingSurfaceInterop.EndDraw");
        }

        if (!shouldDispose)
        {
            _isReady = _drawSucceeded;
        }
    }

    private void ReleaseDrawInterop()
    {
        if (_drawContext != IntPtr.Zero)
        {
            Marshal.Release(_drawContext);
            _drawContext = IntPtr.Zero;
        }

        if (_surfaceInterop != IntPtr.Zero)
        {
            Marshal.Release(_surfaceInterop);
            _surfaceInterop = IntPtr.Zero;
        }
    }

    private void DisposeCore()
    {
        _disposed = true;
        _isReady = false;

        // 先断开 visual 对 brush 的引用，再释放 visual；surface 最后释放。
        try
        {
            _sprite.Brush = null;
        }
        catch (ObjectDisposedException)
        {
            // 父容器可能已经先释放了 wrapper；此时 visual 已不可写。
        }

        _wrapper.Dispose();
        _brush.Dispose();
        _surface.Dispose();
        _onDisposed?.Invoke();
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_disposePending)
        {
            throw new InvalidOperationException("图标节点已请求释放。");
        }
    }

    private void ThrowIfWrongThread()
    {
        if (_ownerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"图标节点只能在创建线程（{_ownerThreadId}）上使用，当前线程为 {Environment.CurrentManagedThreadId}。");
        }
    }

    private static void ThrowForHResult(int hr, string operation)
    {
        if (CompositionDeviceLostException.IsDeviceLostHResult(hr))
        {
            throw new CompositionDeviceLostException(
                $"{operation} 失败：0x{hr:X8}。",
                hr,
                CompositionDeviceLostException.IsResetHResult(hr),
                operation);
        }

        throw new InvalidOperationException($"{operation} 失败：0x{hr:X8}。");
    }
}
