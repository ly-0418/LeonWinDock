using System.Runtime.InteropServices;
using System.Text;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>Shell 图标提取与 WIC 解码的组合层。</summary>
internal static class IconExtraction
{
    private const uint ShgsiIcon = 0x000000100;
    private const uint ShgsiLargeIcon = 0x000000000;
    private static readonly Guid IidShellItemImageFactory = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    public static byte[] ExtractPng(IconSource source, int targetPixelSize)
    {
        var image = source.Kind switch
        {
            ResolvedIconKind.ShellItem => ExtractShellItem(source.ShellItemPath!),
            ResolvedIconKind.ImageFile => WicInterop.DecodeFile(source.FilePath!),
            ResolvedIconKind.IconResource => ExtractIconResource(source.IconResourcePath!, source.IconIndex),
            ResolvedIconKind.PackageLogo => ExtractPackageLogo(source.PackageAumid!),
            ResolvedIconKind.StockIcon => ExtractStockIcon(source.StockIconId),
            _ => throw new IconSourceException(AppIconFailureKind.Unknown, "未知图标来源。"),
        };

        return IconCanvasEncoder.CreatePng(image, targetPixelSize);
    }

    private static WicImageData ExtractShellItem(string path)
    {
        var iid = IidShellItemImageFactory;
        var hr = Native.SHCreateItemFromParsingName(
            path,
            IntPtr.Zero,
            ref iid,
            out var factoryPointer);
        CheckHr(hr, $"SHCreateItemFromParsingName({path})");

        object? factoryObject = null;
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            factoryObject = Marshal.GetObjectForIUnknown(factoryPointer);
            var factory = (IShellItemImageFactory)factoryObject;
            var size = new Native.Size(512, 512);
            hr = factory.GetImage(size, Native.Siigbf.IconOnly | Native.Siigbf.BiggerSizeOk, out bitmap);
            CheckHr(hr, $"IShellItemImageFactory.GetImage({path})");
            if (bitmap == IntPtr.Zero)
            {
                throw new IconSourceException(AppIconFailureKind.NoIcon, "Shell 没有返回图标位图。");
            }

            return WicInterop.DecodeHBitmap(bitmap);
        }
        finally
        {
            if (bitmap != IntPtr.Zero)
            {
                Native.DeleteObject(bitmap);
            }

            if (factoryObject is not null)
            {
                Marshal.FinalReleaseComObject(factoryObject);
            }

            if (factoryPointer != IntPtr.Zero)
            {
                Marshal.Release(factoryPointer);
            }
        }
    }

    private static WicImageData ExtractIconResource(string path, int iconIndex)
    {
        IntPtr large = IntPtr.Zero;
        IntPtr small = IntPtr.Zero;
        try
        {
            var count = Native.ExtractIconEx(path, iconIndex, out large, out small, 1);
            if (count == 0 || (large == IntPtr.Zero && small == IntPtr.Zero))
            {
                throw new IconSourceException(
                    AppIconFailureKind.NoIcon,
                    $"图标资源 {path}#{iconIndex} 没有可用图标。");
            }

            return WicInterop.DecodeHIcon(large != IntPtr.Zero ? large : small);
        }
        finally
        {
            if (large != IntPtr.Zero)
            {
                Native.DestroyIcon(large);
            }

            if (small != IntPtr.Zero)
            {
                Native.DestroyIcon(small);
            }
        }
    }

    private static WicImageData ExtractStockIcon(int stockIconId)
    {
        var info = new Native.StockIconInfo
        {
            Size = (uint)Marshal.SizeOf<Native.StockIconInfo>(),
        };
        var hr = Native.SHGetStockIconInfo(stockIconId, ShgsiIcon | ShgsiLargeIcon, ref info);
        CheckHr(hr, $"SHGetStockIconInfo({stockIconId})");
        if (info.Icon == IntPtr.Zero)
        {
            throw new IconSourceException(AppIconFailureKind.NoIcon, "系统图标没有返回 HICON。");
        }

        try
        {
            return WicInterop.DecodeHIcon(info.Icon);
        }
        finally
        {
            Native.DestroyIcon(info.Icon);
        }
    }

    private static WicImageData ExtractPackageLogo(string aumid)
    {
        // AppsFolder 是公开 Shell 命名空间，GetImage 仍走 IShellItemImageFactory；
        // 不把 .lnk 快捷方式图标或快捷方式箭头带入结果。
        var shellPath = "shell:AppsFolder\\" + aumid;
        return ExtractShellItem(shellPath);
    }

    private static void CheckHr(int hr, string operation)
    {
        if (hr < 0)
        {
            throw new IconSourceException(
                WicInterop.MapHResult(hr),
                $"{operation} 失败：0x{hr:X8}。",
                hr);
        }
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(Native.Size size, Native.Siigbf flags, out IntPtr bitmap);
    }

    private static class Native
    {
        [Flags]
        internal enum Siigbf
        {
            None = 0,
            BiggerSizeOk = 0x01,
            MemoryOnly = 0x02,
            IconOnly = 0x04,
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Size
        {
            internal Size(int width, int height)
            {
                Width = width;
                Height = height;
            }

            internal int Width;
            internal int Height;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct StockIconInfo
        {
            internal uint Size;
            internal IntPtr Icon;
            internal int SystemImageIndex;
            internal int IconIndex;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            internal string Path;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        internal static extern int SHCreateItemFromParsingName(
            string path,
            IntPtr bindContext,
            ref Guid interfaceId,
            out IntPtr shellItem);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        internal static extern int ExtractIconEx(
            string file,
            int iconIndex,
            out IntPtr largeIcon,
            out IntPtr smallIcon,
            int iconCount);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        internal static extern int SHGetStockIconInfo(
            int stockIcon,
            uint flags,
            ref StockIconInfo info);

        [DllImport("gdi32.dll", PreserveSig = true)]
        internal static extern bool DeleteObject(IntPtr handle);

        [DllImport("user32.dll", PreserveSig = true)]
        internal static extern bool DestroyIcon(IntPtr handle);
    }
}
