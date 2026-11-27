using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>WIC 原始互操作的最小封装。像素统一为 32bppPBGRA。</summary>
internal static class WicInterop
{
    private const uint GenericRead = 0x80000000;
    private const int WicDecodeMetadataCacheOnDemand = 0;
    [ThreadStatic]
    private static IntPtr _cachedFactory;
    private static readonly Guid ClsidWicImagingFactory2 = new("cacaf262-9370-4615-a13b-9f5539da4c0a");
    private static readonly Guid IidWicImagingFactory = new("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
    private static readonly Guid GuidWicPixelFormat32bppPBgra = new("6fddc324-4e03-4bfe-b185-3d77768dc910");

    public static WicImageData DecodeFile(string path)
    {
        IntPtr factory = IntPtr.Zero;
        IntPtr decoder = IntPtr.Zero;
        IntPtr frame = IntPtr.Zero;
        try
        {
            CreateFactory(out factory);
            var createDecoder = RawCom.GetMethod<Native.CreateDecoderFromFilenameDelegate>(factory, 3);
            var hr = createDecoder(factory, path, IntPtr.Zero, GenericRead, WicDecodeMetadataCacheOnDemand, out decoder);
            CheckHr(hr, $"WIC CreateDecoderFromFilename({path})");

            var getFrame = RawCom.GetMethod<Native.GetFrameDelegate>(decoder, 13);
            hr = getFrame(decoder, 0, out frame);
            CheckHr(hr, "WIC GetFrame(0)");
            return DecodeSource(frame);
        }
        finally
        {
            RawCom.Release(ref frame);
            RawCom.Release(ref decoder);
            // WIC 工厂按线程复用，生命周期与解码线程一致，不随单次解码释放。
        }
    }

    public static WicImageData DecodeHBitmap(IntPtr hBitmap)
    {
        if (hBitmap == IntPtr.Zero)
        {
            throw new IconSourceException(AppIconFailureKind.NoIcon, "Shell 返回了空 HBITMAP。");
        }

        IntPtr factory = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            CreateFactory(out factory);
            var createBitmap = RawCom.GetMethod<Native.CreateBitmapFromHBITMAPDelegate>(factory, 21);
            var hr = createBitmap(factory, hBitmap, IntPtr.Zero, 0, out bitmap);
            CheckHr(hr, "WIC CreateBitmapFromHBITMAP");
            return DecodeSource(bitmap);
        }
        finally
        {
            RawCom.Release(ref bitmap);
            // WIC 工厂按线程复用，生命周期与解码线程一致，不随单次解码释放。
        }
    }

    public static WicImageData DecodeHIcon(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero)
        {
            throw new IconSourceException(AppIconFailureKind.NoIcon, "Shell 返回了空 HICON。");
        }

        IntPtr factory = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            CreateFactory(out factory);
            var createBitmap = RawCom.GetMethod<Native.CreateBitmapFromHICONDelegate>(factory, 22);
            var hr = createBitmap(factory, hIcon, out bitmap);
            CheckHr(hr, "WIC CreateBitmapFromHICON");
            return DecodeSource(bitmap);
        }
        finally
        {
            RawCom.Release(ref bitmap);
            // WIC 工厂按线程复用，生命周期与解码线程一致，不随单次解码释放。
        }
    }

    public static WicDecodedImage DecodePng(ReadOnlySpan<byte> png)
    {
        if (png.IsEmpty)
        {
            throw new IconSourceException(AppIconFailureKind.DecodeFailed, "PNG 数据为空。");
        }

        IntPtr factory = IntPtr.Zero;
        IntPtr stream = IntPtr.Zero;
        IntPtr decoder = IntPtr.Zero;
        IntPtr frame = IntPtr.Zero;
        IntPtr converter = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            CreateFactory(out factory);
            var createStream = RawCom.GetMethod<Native.CreateStreamDelegate>(factory, 14);
            var hr = createStream(factory, out stream);
            CheckHr(hr, "WIC CreateStream");

            buffer = Marshal.AllocHGlobal(png.Length);
            Marshal.Copy(png.ToArray(), 0, buffer, png.Length);
            var initializeStream = RawCom.GetMethod<Native.InitializeStreamFromMemoryDelegate>(stream, 16);
            hr = initializeStream(stream, buffer, checked((uint)png.Length));
            CheckHr(hr, "IWICStream.InitializeFromMemory");

            var createDecoder = RawCom.GetMethod<Native.CreateDecoderFromStreamDelegate>(factory, 4);
            hr = createDecoder(factory, stream, IntPtr.Zero, WicDecodeMetadataCacheOnDemand, out decoder);
            CheckHr(hr, "WIC CreateDecoderFromStream");

            var getFrame = RawCom.GetMethod<Native.GetFrameDelegate>(decoder, 13);
            hr = getFrame(decoder, 0, out frame);
            CheckHr(hr, "WIC GetFrame(0)");

            var createConverter = RawCom.GetMethod<Native.CreateFormatConverterDelegate>(factory, 10);
            hr = createConverter(factory, out converter);
            CheckHr(hr, "WIC CreateFormatConverter");

            var initialize = RawCom.GetMethod<Native.InitializeFormatConverterDelegate>(converter, 8);
            var destinationFormat = GuidWicPixelFormat32bppPBgra;
            hr = initialize(
                converter,
                frame,
                ref destinationFormat,
                0,
                IntPtr.Zero,
                0.0,
                0);
            CheckHr(hr, "WIC InitializeFormatConverter(32bppPBGRA)");

            // WIC 的 decoder 可能在 D2D 后续读取时才真正拉取像素。先把像素缓存到
            // IWICBitmap，避免流内存/临时缓冲区释放后出现 WINCODEC_ERR_BADIMAGE。
            var createBitmapFromSource = RawCom.GetMethod<Native.CreateBitmapFromSourceDelegate>(factory, 18);
            hr = createBitmapFromSource(factory, converter, 2, out bitmap);
            CheckHr(hr, "WIC CreateBitmapFromSource");

            var data = ReadPixels(converter);
            var result = new WicDecodedImage(data, bitmap);
            bitmap = IntPtr.Zero; // ownership transferred to WicDecodedImage
            return result;
        }
        finally
        {
            RawCom.Release(ref bitmap);
            RawCom.Release(ref converter);
            RawCom.Release(ref frame);
            RawCom.Release(ref decoder);
            RawCom.Release(ref stream);
            // WIC 工厂按线程复用，生命周期与解码线程一致，不随单次解码释放。
            if (buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    private static WicImageData DecodeSource(IntPtr source)
    {
        IntPtr factory = IntPtr.Zero;
        IntPtr converter = IntPtr.Zero;
        try
        {
            CreateFactory(out factory);
            var createConverter = RawCom.GetMethod<Native.CreateFormatConverterDelegate>(factory, 10);
            var hr = createConverter(factory, out converter);
            CheckHr(hr, "WIC CreateFormatConverter");

            var initialize = RawCom.GetMethod<Native.InitializeFormatConverterDelegate>(converter, 8);
            var destinationFormat = GuidWicPixelFormat32bppPBgra;
            hr = initialize(
                converter,
                source,
                ref destinationFormat,
                0,
                IntPtr.Zero,
                0.0,
                0);
            CheckHr(hr, "WIC InitializeFormatConverter(32bppPBGRA)");
            return ReadPixels(converter);
        }
        finally
        {
            RawCom.Release(ref converter);
            // WIC 工厂按线程复用，生命周期与解码线程一致，不随单次解码释放。
        }
    }

    private static WicImageData ReadPixels(IntPtr converter)
    {
        var getSize = RawCom.GetMethod<Native.GetSizeDelegate>(converter, 3);
        var hr = getSize(converter, out var width, out var height);
        CheckHr(hr, "WIC GetSize");
        if (width == 0 || height == 0 || width > 4096 || height > 4096)
        {
            throw new IconSourceException(
                AppIconFailureKind.UnsupportedFormat,
                $"WIC 返回了不支持的图像尺寸 {width}x{height}。");
        }

        var stride = checked(width * 4);
        var bufferSize = checked(stride * height);
        var buffer = Marshal.AllocHGlobal(checked((int)bufferSize));
        try
        {
            var copyPixels = RawCom.GetMethod<Native.CopyPixelsDelegate>(converter, 7);
            hr = copyPixels(converter, IntPtr.Zero, stride, bufferSize, buffer);
            CheckHr(hr, "WIC CopyPixels");

            var bytes = new byte[checked((int)bufferSize)];
            Marshal.Copy(buffer, bytes, 0, bytes.Length);
            return new WicImageData((int)width, (int)height, bytes);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void CreateFactory(out IntPtr factory)
    {
        if (_cachedFactory != IntPtr.Zero)
        {
            factory = _cachedFactory;
            return;
        }

        var clsid = ClsidWicImagingFactory2;
        var iid = IidWicImagingFactory;
        var hr = Native.CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out factory);
        CheckHr(hr, "CoCreateInstance WICImagingFactory2");
        _cachedFactory = factory;
    }

    private static void CheckHr(int hr, string operation)
    {
        if (hr < 0)
        {
            throw new IconSourceException(MapHResult(hr), $"{operation} 失败：0x{hr:X8}。", hr);
        }
    }

    internal static AppIconFailureKind MapHResult(int hr) =>
        hr switch
        {
            unchecked((int)0x80070002) or unchecked((int)0x8007007E) => AppIconFailureKind.SourceNotFound,
            unchecked((int)0x80070005) => AppIconFailureKind.AccessDenied,
            unchecked((int)0x88982F50) => AppIconFailureKind.DecodeFailed,
            unchecked((int)0x8007007B) => AppIconFailureKind.InvalidShortcut,
            _ => AppIconFailureKind.ShellFailure,
        };

    private static class Native
    {
        [DllImport("ole32.dll", PreserveSig = true)]
        internal static extern int CoCreateInstance(
            ref Guid classId,
            IntPtr outer,
            uint classContext,
            ref Guid interfaceId,
            out IntPtr instance);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        internal delegate int CreateDecoderFromFilenameDelegate(
            IntPtr self,
            [MarshalAs(UnmanagedType.LPWStr)] string filename,
            IntPtr vendor,
            uint desiredAccess,
            int metadataOptions,
            out IntPtr decoder);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int CreateStreamDelegate(IntPtr self, out IntPtr stream);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int InitializeStreamFromMemoryDelegate(
            IntPtr self,
            IntPtr buffer,
            uint bufferSize);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int CreateDecoderFromStreamDelegate(
            IntPtr self,
            IntPtr stream,
            IntPtr vendor,
            int metadataOptions,
            out IntPtr decoder);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int GetFrameDelegate(IntPtr self, uint index, out IntPtr frame);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int GetSizeDelegate(IntPtr self, out uint width, out uint height);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int CreateFormatConverterDelegate(IntPtr self, out IntPtr converter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int CreateBitmapFromSourceDelegate(
            IntPtr self,
            IntPtr source,
            int cacheOption,
            out IntPtr bitmap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int InitializeFormatConverterDelegate(
            IntPtr self,
            IntPtr source,
            ref Guid destinationFormat,
            int ditherType,
            IntPtr palette,
            double alphaThresholdPercent,
            int paletteType);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int CopyPixelsDelegate(
            IntPtr self,
            IntPtr rectangle,
            uint stride,
            uint bufferSize,
            IntPtr buffer);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int CreateBitmapFromHBITMAPDelegate(
            IntPtr self,
            IntPtr hBitmap,
            IntPtr palette,
            uint alphaOptions,
            out IntPtr bitmap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        internal delegate int CreateBitmapFromHICONDelegate(
            IntPtr self,
            IntPtr hIcon,
            out IntPtr bitmap);
    }
}

internal sealed record WicImageData(int Width, int Height, byte[] Bgra);

/// <summary>PNG 解码后仍持有 WIC 源，供 D2D CreateBitmapFromWicBitmap 使用。</summary>
internal sealed class WicDecodedImage : IDisposable
{
    private IntPtr _bitmap;
    private bool _disposed;

    public WicDecodedImage(WicImageData data, IntPtr bitmap)
    {
        Data = data;
        _bitmap = bitmap;
    }

    public WicImageData Data { get; }

    public IntPtr SourcePointer => _bitmap;

    public IntPtr ConverterPointer => _bitmap;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        RawCom.Release(ref _bitmap);
    }
}
