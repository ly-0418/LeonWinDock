using System.Runtime.InteropServices;
using LeonWinDock.Platform.Windows.Apps;
using Microsoft.Graphics.DirectX;
using Microsoft.UI.Composition;
using Windows.Foundation;
using WinRT;

namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>
/// 宿主线程独占的 PNG→Composition renderer。拥有 D3D11/D2D 设备和
/// CompositionGraphicsDevice；图标节点拥有 surface/brush/visual。
/// </summary>
public sealed class CompositionPngRenderer : IDisposable
{
    private readonly Compositor _compositor;
    private readonly int _ownerThreadId;
    private readonly Action? _onNodeCreated;
    private readonly Action? _onNodeDisposed;
    private IntPtr _d3dDevice;
    private IntPtr _dxgiDevice;
    private IntPtr _d2dDevice;
    private IntPtr _compositorInterop;
    private readonly List<CompositionGraphicsDevice> _graphicsDevices = [];
    private bool _disposed;
    private bool _isDeviceLost;
    private int _generation;
    private int _activeIconNodeCount;

    /// <summary>仅供集成测试：在创建节点前模拟指定的设备丢失 HRESULT。</summary>
    internal int? ForcedCreateNodeFailureHResultForTest { get; set; }

    internal CompositionPngRenderer(
        Compositor compositor,
        int ownerThreadId,
        Action? onNodeCreated = null,
        Action? onNodeDisposed = null)
    {
        _compositor = compositor;
        _ownerThreadId = ownerThreadId;
        _onNodeCreated = onNodeCreated;
        _onNodeDisposed = onNodeDisposed;

        var d3dDevice = IntPtr.Zero;
        var dxgiDevice = IntPtr.Zero;
        var d2dDevice = IntPtr.Zero;
        IntPtr compositorInterop = IntPtr.Zero;
        try
        {
            var flags = D3D11CreateDeviceFlags.BgraSupport;
            var hr = Native.D3D11CreateDevice(
                IntPtr.Zero,
                D3DDriverType.Hardware,
                IntPtr.Zero,
                (uint)flags,
                IntPtr.Zero,
                0,
                D3D11SdkVersion,
                out d3dDevice,
                out _,
                out var immediateContext);
            CheckHr(hr, "D3D11CreateDevice");
            if (immediateContext != IntPtr.Zero)
            {
                Marshal.Release(immediateContext);
            }

            var iidDxgiDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            hr = Marshal.QueryInterface(d3dDevice, in iidDxgiDevice, out dxgiDevice);
            CheckHr(hr, "QueryInterface IDXGIDevice");

            hr = Native.D2D1CreateDevice(dxgiDevice, IntPtr.Zero, out d2dDevice);
            CheckHr(hr, "D2D1CreateDevice");

            var compositorUnknown = Marshal.GetIUnknownForObject(_compositor);
            var iidCompositorInterop = new Guid("FAB19398-6D19-4D8A-B752-8F096C396069");
            hr = Marshal.QueryInterface(compositorUnknown, in iidCompositorInterop, out compositorInterop);
            Marshal.Release(compositorUnknown);
            CheckHr(hr, "QueryInterface ICompositorInterop");

            _d3dDevice = d3dDevice;
            _dxgiDevice = dxgiDevice;
            _d2dDevice = d2dDevice;
            _compositorInterop = compositorInterop;
            compositorInterop = IntPtr.Zero;
        }
        catch
        {
            RawCom.Release(ref compositorInterop);
            RawCom.Release(ref d2dDevice);
            RawCom.Release(ref dxgiDevice);
            RawCom.Release(ref d3dDevice);
            throw;
        }
        finally
        {
            RawCom.Release(ref compositorInterop);
        }
    }

    public bool IsDeviceLost => _isDeviceLost;

    public int Generation => _generation;

    public int ActiveIconNodeCount => _activeIconNodeCount;

    /// <summary>仅供集成测试：当前存活节点持有的 GraphicsDevice 数量。</summary>
    internal int GraphicsDeviceCount => _graphicsDevices.Count;

    public event EventHandler<CompositionDeviceLostEventArgs>? DeviceLost;

    public CompositionIconNode CreateIconNode(
        ReadOnlyMemory<byte> encodedPng,
        int pixelWidth,
        int pixelHeight,
        float displaySizeDip)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (pixelWidth <= 0 || pixelHeight <= 0 || encodedPng.IsEmpty)
        {
            throw new ArgumentException("图标 PNG 和像素尺寸必须有效。", nameof(encodedPng));
        }

        if (!float.IsFinite(displaySizeDip) || displaySizeDip <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(displaySizeDip), "DIP 尺寸必须是有限正数。");
        }

        if (_isDeviceLost)
        {
            throw new CompositionDeviceLostException(
                "图标 renderer 已处于设备丢失状态，必须先重建。",
                DeviceRemovedHResult,
                false,
                "CreateIconNode");
        }

        WicDecodedImage? decoded = null;
        CompositionGraphicsDevice? graphicsDevice = null;
        CompositionDrawingSurface? surface = null;
        CompositionSurfaceBrush? brush = null;
        SpriteVisual? sprite = null;
        CompositionVisualNode? wrapper = null;
        CompositionIconNode? node = null;
        var nodePublished = false;
        try
        {
            decoded = WicInterop.DecodePng(encodedPng.Span);
            if (ForcedCreateNodeFailureHResultForTest is int forcedHResult)
            {
                throw new CompositionDeviceLostException(
                    $"测试注入设备丢失：0x{forcedHResult:X8}。",
                    forcedHResult,
                    CompositionDeviceLostException.IsResetHResult(forcedHResult),
                    "CreateIconNode");
            }

            // 每个 surface 使用独立的 CompositionGraphicsDevice，但共享同一个 ID2D1Device。
            // 同 device 多 surface 在 WASDK 2.7.0 + Microsoft.UI.Composition 下只有首个呈现。
            graphicsDevice = CreateGraphicsDevice();
            surface = graphicsDevice.CreateDrawingSurface(
                new Size(pixelWidth, pixelHeight),
                DirectXPixelFormat.B8G8R8A8UIntNormalized,
                DirectXAlphaMode.Premultiplied);
            brush = _compositor.CreateSurfaceBrush(surface);
            brush.Stretch = CompositionStretch.Fill;
            sprite = _compositor.CreateSpriteVisual();
            wrapper = new CompositionVisualNode(_compositor, sprite, _ownerThreadId);
            wrapper.SetSurfaceBrush(brush);
            wrapper.SetBounds(0f, 0f, displaySizeDip, displaySizeDip);

            node = new CompositionIconNode(
                _compositor,
                wrapper,
                sprite,
                brush,
                surface,
                graphicsDevice,
                encodedPng.ToArray(),
                _ownerThreadId,
                pixelWidth,
                pixelHeight,
                displaySizeDip,
                OnNodeDisposed,
                OnGraphicsDeviceReplaced);
            wrapper = null; // ownership moved to node
            sprite = null;
            brush = null;
            surface = null;
            graphicsDevice = null;

            node.BeginDraw();
            try
            {
                node.Draw(decoded, pixelWidth, pixelHeight);
            }
            finally
            {
                node.EndDraw();
            }

            node.SetOpacity(0f);
            _activeIconNodeCount++;
            _onNodeCreated?.Invoke();
            nodePublished = true;
            return node;
        }
        catch (CompositionDeviceLostException exception)
        {
            MarkDeviceLost(exception);
            throw;
        }
        finally
        {
            decoded?.Dispose();
            surface?.Dispose();
            brush?.Dispose();

            if (!nodePublished)
            {
                if (node is not null)
                {
                    node.Dispose();
                }
                else if (wrapper is not null)
                {
                    wrapper.Dispose();
                }
                else
                {
                    sprite?.Dispose();
                }
            }

            if (graphicsDevice is not null)
            {
                _graphicsDevices.Remove(graphicsDevice);
                graphicsDevice.Dispose();
            }
        }
    }

    /// <summary>用构造时保留的同一个 ID2D1Device 创建一个新的 CompositionGraphicsDevice。</summary>
    private CompositionGraphicsDevice CreateGraphicsDevice()
    {
        if (_compositorInterop == IntPtr.Zero)
        {
            throw new InvalidOperationException("ICompositorInterop 已被释放，无法创建 GraphicsDevice。");
        }

        IntPtr graphicsDeviceAbi = IntPtr.Zero;
        try
        {
            var createGraphicsDevice = RawCom.GetMethod<CompositionDelegates.CreateGraphicsDeviceDelegate>(
                _compositorInterop,
                3);
            var hr = createGraphicsDevice(_compositorInterop, _d2dDevice, out graphicsDeviceAbi);
            CheckHr(hr, "ICompositorInterop.CreateGraphicsDevice (per-surface)");

            var graphicsDevice = MarshalInspectable<CompositionGraphicsDevice>.FromAbi(graphicsDeviceAbi);
            _graphicsDevices.Add(graphicsDevice);
            return graphicsDevice;
        }
        finally
        {
            RawCom.Release(ref graphicsDeviceAbi);
        }
    }

    /// <summary>在 renderer 仍存活时裁剪图形设备；失败不改变节点生命周期。</summary>
    public void Trim()
    {
        if (_disposed || _isDeviceLost)
        {
            return;
        }

        ThrowIfWrongThread();
        foreach (var graphicsDevice in _graphicsDevices.ToArray())
        {
            try
            {
                graphicsDevice.Trim();
            }
            catch (ObjectDisposedException)
            {
                _isDeviceLost = true;
            }
            catch (Exception exception) when (CompositionDeviceLostException.IsDeviceLostHResult(exception.HResult))
            {
                _isDeviceLost = true;
            }
        }
    }

    /// <summary>仅供 Dock/集成测试注入设备丢失，模拟真实渲染失败事件。</summary>
    internal void SimulateDeviceLostForTest(int hresult)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        MarkDeviceLost(new CompositionDeviceLostException(
            $"测试注入设备丢失：0x{hresult:X8}。",
            hresult,
            CompositionDeviceLostException.IsResetHResult(hresult),
            "SimulateDeviceLostForTest"));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        ThrowIfWrongThread();
        _disposed = true;

        if (!_isDeviceLost)
        {
            foreach (var graphicsDevice in _graphicsDevices.ToArray())
            {
                try
                {
                    graphicsDevice.Trim();
                }
                catch (ObjectDisposedException)
                {
                    _isDeviceLost = true;
                }
                catch (Exception exception) when (CompositionDeviceLostException.IsDeviceLostHResult(exception.HResult))
                {
                    _isDeviceLost = true;
                }
            }
        }

        foreach (var graphicsDevice in _graphicsDevices)
        {
            graphicsDevice.Dispose();
        }

        _graphicsDevices.Clear();
        RawCom.Release(ref _compositorInterop);
        RawCom.Release(ref _d2dDevice);
        RawCom.Release(ref _dxgiDevice);
        RawCom.Release(ref _d3dDevice);
    }

    private void OnNodeDisposed(CompositionGraphicsDevice graphicsDevice)
    {
        if (_activeIconNodeCount > 0)
        {
            _activeIconNodeCount--;
        }

        _graphicsDevices.Remove(graphicsDevice);
        _onNodeDisposed?.Invoke();
    }

    private void OnGraphicsDeviceReplaced(
        CompositionGraphicsDevice oldDevice,
        CompositionGraphicsDevice newDevice)
    {
        _graphicsDevices.Remove(oldDevice);
        if (!_graphicsDevices.Contains(newDevice))
        {
            _graphicsDevices.Add(newDevice);
        }
    }

    private void MarkDeviceLost(CompositionDeviceLostException exception)
    {
        if (_isDeviceLost)
        {
            return;
        }

        _isDeviceLost = true;
        _generation++;
        try
        {
            DeviceLost?.Invoke(
                this,
                new CompositionDeviceLostEventArgs
                {
                    Generation = _generation,
                    HResult = exception.HResult,
                    Operation = exception.Operation ?? "unknown",
                });
        }
        catch
        {
            // 事件订阅方的异常不能破坏原始设备丢失路径。
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private void ThrowIfWrongThread()
    {
        if (_ownerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"图标 renderer 只能在创建线程（{_ownerThreadId}）上使用，当前线程为 {Environment.CurrentManagedThreadId}。");
        }
    }

    private static void CheckHr(int hr, string operation)
    {
        if (hr < 0)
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

    private const int DeviceRemovedHResult = unchecked((int)0x887A0005);
    private const uint D3D11SdkVersion = 7;

    private enum D3DDriverType
    {
        Hardware = 1,
    }

    [Flags]
    private enum D3D11CreateDeviceFlags : uint
    {
        BgraSupport = 0x20,
    }

    private static class Native
    {
        [DllImport("d3d11.dll", PreserveSig = true)]
        internal static extern int D3D11CreateDevice(
            IntPtr adapter,
            D3DDriverType driverType,
            IntPtr software,
            uint flags,
            IntPtr featureLevels,
            uint featureLevelsCount,
            uint sdkVersion,
            out IntPtr device,
            out int featureLevel,
            out IntPtr immediateContext);

        [DllImport("d2d1.dll", PreserveSig = true)]
        internal static extern int D2D1CreateDevice(
            IntPtr dxgiDevice,
            IntPtr creationProperties,
            out IntPtr d2dDevice);
    }
}
