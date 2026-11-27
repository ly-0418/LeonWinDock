using System.Runtime.InteropServices;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

/// <summary>
/// 适配器级 GPU 显存查询。IDXGIAdapter3::QueryVideoMemoryInfo 的 vtable 槽位为 14
/// （Gate1B 已实测确认）；数值包含适配器上其他进程，不能归因于单一进程。
/// </summary>
internal sealed class GpuMemoryProbe : IDisposable
{
    private const int QueryVideoMemoryInfoVtableIndex = 14;
    private readonly nint _d3dDevice;
    private readonly nint _dxgiDevice;
    private readonly nint _adapter3;
    private bool _disposed;

    internal GpuMemoryProbe()
    {
        var hr = D3D11CreateDevice(
            nint.Zero,
            1,
            nint.Zero,
            0x20,
            nint.Zero,
            0,
            7,
            out _d3dDevice,
            out _,
            out var immediateContext);
        if (hr < 0)
        {
            throw new InvalidOperationException($"D3D11CreateDevice 失败：0x{hr:X8}");
        }

        if (immediateContext != nint.Zero)
        {
            Marshal.Release(immediateContext);
        }

        var iidDxgiDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        hr = Marshal.QueryInterface(_d3dDevice, in iidDxgiDevice, out _dxgiDevice);
        if (hr < 0)
        {
            throw new InvalidOperationException($"QueryInterface IDXGIDevice 失败：0x{hr:X8}");
        }

        var getAdapter = GetMethod<GetAdapterDelegate>(_dxgiDevice, 7);
        hr = getAdapter(_dxgiDevice, out var adapter);
        if (hr < 0)
        {
            throw new InvalidOperationException($"IDXGIDevice.GetAdapter 失败：0x{hr:X8}");
        }

        var iidAdapter3 = new Guid("645967A4-1392-4310-A798-8053CE3E93FD");
        hr = Marshal.QueryInterface(adapter, in iidAdapter3, out _adapter3);
        Marshal.Release(adapter);
        if (hr < 0)
        {
            throw new InvalidOperationException($"QueryInterface IDXGIAdapter3 失败：0x{hr:X8}");
        }
    }

    internal (long Local, long NonLocal) Query()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var query = GetMethod<QueryVideoMemoryInfoDelegate>(_adapter3, QueryVideoMemoryInfoVtableIndex);
        var local = query(_adapter3, 0, 0, out var localInfo) >= 0 ? (long)localInfo.CurrentUsage : -1;
        var nonLocal = query(_adapter3, 0, 1, out var nonLocalInfo) >= 0 ? (long)nonLocalInfo.CurrentUsage : -1;
        return (local, nonLocal);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_adapter3 != nint.Zero)
        {
            Marshal.Release(_adapter3);
        }

        if (_dxgiDevice != nint.Zero)
        {
            Marshal.Release(_dxgiDevice);
        }

        if (_d3dDevice != nint.Zero)
        {
            Marshal.Release(_d3dDevice);
        }
    }

    private static T GetMethod<T>(nint instance, int index) where T : Delegate
    {
        var vtable = Marshal.ReadIntPtr(instance);
        var method = Marshal.ReadIntPtr(vtable, index * nint.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(method);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetAdapterDelegate(nint self, out nint adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryVideoMemoryInfoDelegate(
        nint self,
        uint nodeIndex,
        int segmentGroup,
        out QueryVideoMemoryInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct QueryVideoMemoryInfo
    {
        public ulong Budget;
        public ulong CurrentUsage;
        public ulong AvailableForReservation;
        public ulong CurrentReservation;
    }

    [DllImport("d3d11.dll", PreserveSig = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int D3D11CreateDevice(
        nint adapter,
        int driverType,
        nint software,
        uint flags,
        nint featureLevels,
        uint featureLevelsCount,
        uint sdkVersion,
        out nint device,
        out int featureLevel,
        out nint immediateContext);
}
