using System.Runtime.InteropServices;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// IApplicationActivationManager::ActivateApplication 的最小封装。
/// 必须由已经 CoInitializeEx 的 STA worker 调用；本类不负责 COM 生命周期。
/// </summary>
internal static class ApplicationActivationInterop
{
    private const uint ClsctxLocalServer = 0x4;
    private const uint ActivateNoErrorUi = 0x2;
    private const int ActivateApplicationVtableSlot = 3;

    private static readonly Guid ApplicationActivationManagerClsid =
        new("45BA127D-10A8-46EA-8AB7-56EA9078943C");

    private static readonly Guid ApplicationActivationManagerIid =
        new("2E941141-7F97-4756-BA1D-9DECDE894A3D");

    internal static ActivationResult Activate(string appUserModelId, string? arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appUserModelId);

        var classId = ApplicationActivationManagerClsid;
        var interfaceId = ApplicationActivationManagerIid;
        var hr = CoCreateInstance(
            ref classId,
            IntPtr.Zero,
            ClsctxLocalServer,
            ref interfaceId,
            out var manager);
        if (hr < 0)
        {
            return new ActivationResult(hr, 0);
        }

        try
        {
            var activate = RawCom.GetMethod<ActivateApplicationDelegate>(
                manager,
                ActivateApplicationVtableSlot);
            var activationHr = activate(
                manager,
                appUserModelId,
                arguments,
                ActivateNoErrorUi,
                out var processId);
            return new ActivationResult(activationHr, processId);
        }
        finally
        {
            RawCom.Release(ref manager);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int ActivateApplicationDelegate(
        IntPtr instance,
        [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
        [MarshalAs(UnmanagedType.LPWStr)] string? arguments,
        uint options,
        out uint processId);

    [DllImport("ole32.dll", PreserveSig = true)]
    private static extern int CoCreateInstance(
        ref Guid classId,
        IntPtr outer,
        uint classContext,
        ref Guid interfaceId,
        out IntPtr instance);
}

internal sealed record ActivationResult(int HResult, uint ProcessId);
