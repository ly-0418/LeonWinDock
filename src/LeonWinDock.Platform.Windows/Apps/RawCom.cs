using System.Runtime.InteropServices;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>从原始 COM 指针读取指定 vtable 槽位的方法。</summary>
internal static class RawCom
{
    public static T GetMethod<T>(IntPtr instance, int index)
        where T : Delegate
    {
        if (instance == IntPtr.Zero)
        {
            throw new ArgumentNullException(nameof(instance));
        }

        var vtable = Marshal.ReadIntPtr(instance);
        var function = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(function);
    }

    public static void Release(ref IntPtr pointer)
    {
        if (pointer != IntPtr.Zero)
        {
            Marshal.Release(pointer);
            pointer = IntPtr.Zero;
        }
    }
}
