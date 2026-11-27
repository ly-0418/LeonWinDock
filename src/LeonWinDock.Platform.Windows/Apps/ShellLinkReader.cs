using System.Runtime.InteropServices;
using System.Text;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// 只读取快捷方式的路径、参数和图标位置。用于避免把 .lnk 自身的 Shell 图标
/// 当作应用图标（那会带快捷方式箭头）。
/// </summary>
internal static class ShellLinkReader
{
    private static readonly Guid ShellLinkClsid = new("00021401-0000-0000-C000-000000000046");
    private static readonly Guid ShellLinkIid = new("000214F9-0000-0000-C000-000000000046");
    private static readonly Guid PersistFileIid = new("0000010B-0000-0000-C000-000000000046");

    public static ShellLinkInfo Read(string shortcutPath)
    {
        IntPtr linkPointer = IntPtr.Zero;
        object? linkObject = null;
        object? persistObject = null;
        try
        {
            var clsid = ShellLinkClsid;
            var iid = ShellLinkIid;
            var hr = NativeShell.CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out linkPointer);
            CheckHr(hr, "CoCreateInstance(IShellLinkW)");
            linkObject = Marshal.GetObjectForIUnknown(linkPointer);
            var link = (IShellLinkW)linkObject;

            var persistUnknown = Marshal.GetIUnknownForObject(linkObject);
            var persistIid = PersistFileIid;
            hr = Marshal.QueryInterface(persistUnknown, in persistIid, out var persistPointer);
            Marshal.Release(persistUnknown);
            CheckHr(hr, "QueryInterface(IPersistFile)");
            try
            {
                persistObject = Marshal.GetObjectForIUnknown(persistPointer);
                var persist = (IPersistFile)persistObject;
                hr = persist.Load(shortcutPath, 0);
                CheckHr(hr, "IPersistFile.Load");
            }
            finally
            {
                if (persistPointer != IntPtr.Zero)
                {
                    Marshal.Release(persistPointer);
                }
            }

            var pathBuffer = new StringBuilder(1024);
            hr = link.GetPath(pathBuffer, pathBuffer.Capacity, IntPtr.Zero, 0);
            CheckHr(hr, "IShellLinkW.GetPath");

            var iconBuffer = new StringBuilder(1024);
            hr = link.GetIconLocation(iconBuffer, iconBuffer.Capacity, out var iconIndex);
            CheckHr(hr, "IShellLinkW.GetIconLocation");

            return new ShellLinkInfo(pathBuffer.ToString(), iconBuffer.ToString(), iconIndex);
        }
        finally
        {
            if (persistObject is not null)
            {
                Marshal.FinalReleaseComObject(persistObject);
            }

            if (linkObject is not null)
            {
                Marshal.FinalReleaseComObject(linkObject);
            }

            if (linkPointer != IntPtr.Zero)
            {
                Marshal.Release(linkPointer);
            }
        }
    }

    private static void CheckHr(int hr, string operation)
    {
        if (hr < 0)
        {
            throw new IconSourceException(
                AppIconFailureKind.InvalidShortcut,
                $"{operation} 失败：0x{hr:X8}。",
                hr);
        }
    }

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        [PreserveSig]
        int GetPath(StringBuilder path, int pathLength, IntPtr findData, int flags);

        [PreserveSig]
        int GetIDList(out IntPtr itemIdList);

        [PreserveSig]
        int SetIDList(IntPtr itemIdList);

        [PreserveSig]
        int GetDescription(StringBuilder description, int descriptionLength);

        [PreserveSig]
        int SetDescription(string description);

        [PreserveSig]
        int GetWorkingDirectory(StringBuilder directory, int directoryLength);

        [PreserveSig]
        int SetWorkingDirectory(string directory);

        [PreserveSig]
        int GetArguments(StringBuilder arguments, int argumentsLength);

        [PreserveSig]
        int SetArguments(string arguments);

        [PreserveSig]
        int GetHotkey(out ushort hotkey);

        [PreserveSig]
        int SetHotkey(ushort hotkey);

        [PreserveSig]
        int GetShowCmd(out int showCommand);

        [PreserveSig]
        int SetShowCmd(int showCommand);

        [PreserveSig]
        int GetIconLocation(StringBuilder iconPath, int iconPathLength, out int iconIndex);

        [PreserveSig]
        int SetIconLocation(string iconPath, int iconIndex);

        [PreserveSig]
        int SetRelativePath(string path, int reserved);

        [PreserveSig]
        int Resolve(IntPtr window, int flags);

        [PreserveSig]
        int SetPath(string path);
    }

    [ComImport]
    [Guid("0000010B-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        [PreserveSig]
        int GetClassID(out Guid classId);

        [PreserveSig]
        int IsDirty();

        [PreserveSig]
        int Load(string fileName, int mode);

        [PreserveSig]
        int Save(string? fileName, bool remember);

        [PreserveSig]
        int SaveCompleted(string fileName);

        [PreserveSig]
        int GetCurFile(out string fileName);
    }

    private static class NativeShell
    {
        [DllImport("ole32.dll", PreserveSig = true)]
        internal static extern int CoCreateInstance(
            ref Guid classId,
            IntPtr outer,
            uint classContext,
            ref Guid interfaceId,
            out IntPtr instance);
    }
}

internal sealed record ShellLinkInfo(string TargetPath, string IconLocation, int IconIndex);
