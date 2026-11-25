using System.ComponentModel;
using System.Runtime.InteropServices;
using LeonWinDock.Platform.Windows.Interop;

namespace LeonWinDock.Platform.Windows.Windowing;

/// <summary>
/// 窗口类的注册与注销管理。同一进程内同名窗口类只注册一次，按引用计数释放，
/// 避免重复注册与提前注销。注销前必须销毁该类的所有窗口。
/// </summary>
internal sealed class WindowClassRegistration : IDisposable
{
    private const string DefaultClassName = "LeonWinDock.NativeWindow";

    private static readonly object Gate = new();
    private static readonly Dictionary<string, ClassEntry> Registry = new(StringComparer.Ordinal);
    private static readonly WindowProcCallback WindowProcThunk = NativeWindow.WindowProc;
    private static readonly nint WindowProcPointer = Marshal.GetFunctionPointerForDelegate(WindowProcThunk);

    private readonly string _className;
    private bool _disposed;

    private WindowClassRegistration(string className)
    {
        _className = className;
    }

    internal string ClassName => _className;

    internal static WindowClassRegistration Acquire(string? className)
    {
        var name = string.IsNullOrWhiteSpace(className) ? DefaultClassName : className.Trim();

        lock (Gate)
        {
            var entry = Registry.TryGetValue(name, out var existing) ? existing : null;
            if (entry is null || entry.Atom == 0)
            {
                entry = Register(name);
                Registry[name] = entry;
            }

            entry.ReferenceCount++;
        }

        return new WindowClassRegistration(name);
    }

    private static ClassEntry Register(string className)
    {
        var instance = NativeMethods.GetModuleHandle(null);
        if (instance == 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "获取模块句柄失败。");
        }

        var namePtr = Marshal.StringToHGlobalUni(className);
        try
        {
            var wndClass = new WndClassEx
            {
                CbSize = (uint)Marshal.SizeOf<WndClassEx>(),
                Style = 0,
                LpfnWndProc = WindowProcPointer,
                HInstance = instance,
                HbrBackground = (nint)Win32Constants.ColorWindow,
                HCursor = NativeMethods.LoadCursor(0, Win32Constants.ArrowCursor),
                LpszClassName = namePtr,
            };

            var atom = NativeMethods.RegisterClassEx(ref wndClass);
            if (atom == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"注册窗口类失败：{className}");
            }

            return new ClassEntry(atom, instance);
        }
        finally
        {
            Marshal.FreeHGlobal(namePtr);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        lock (Gate)
        {
            var entry = Registry.TryGetValue(_className, out var existing) ? existing : null;
            if (entry is null)
            {
                return;
            }

            entry.ReferenceCount--;
            if (entry.ReferenceCount > 0)
            {
                return;
            }

            // 注销被拒绝（通常因为该类的窗口尚未全部销毁，例如在 WM_DESTROY 处理过程中释放）时，
            // 系统里的窗口类仍然存在：保留登记项，下次直接复用；若此时仍移除登记项，
            // 再次注册会因“类已存在”而失败。注销成功才移除。
            if (NativeMethods.UnregisterClass(_className, entry.Instance))
            {
                Registry.Remove(_className);
            }
        }
    }

    private sealed class ClassEntry(ushort atom, nint instance)
    {
        internal ushort Atom { get; } = atom;

        internal nint Instance { get; } = instance;

        internal int ReferenceCount { get; set; }
    }
}
