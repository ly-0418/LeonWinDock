using System.Globalization;
using System.IO.Compression;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// 把 WIC 的预乘 BGRA 图像去除透明边距、按内容最长边缩放到画布的 80% 并居中，
/// 再编码为透明正方形 PNG。只做等比缩放，不做非等比拉伸。
/// </summary>
internal static class IconCanvasEncoder
{
    private const double ContentCanvasRatio = 0.80;
    public static byte[] CreatePng(WicImageData source, int targetPixelSize)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (targetPixelSize <= 0 || targetPixelSize > 256)
        {
            throw new IconSourceException(AppIconFailureKind.InvalidRequest, "目标图标边长超出 v1 范围。");
        }

        var content = FindContentBounds(source) ?? new ContentBounds(0, 0, source.Width, source.Height);
        var contentMaxEdge = Math.Max(1, (int)Math.Round(targetPixelSize * ContentCanvasRatio));
        var scale = Math.Min(
            (double)contentMaxEdge / content.Width,
            (double)contentMaxEdge / content.Height);
        var fitWidth = Math.Max(1, (int)Math.Round(content.Width * scale));
        var fitHeight = Math.Max(1, (int)Math.Round(content.Height * scale));
        var offsetX = (targetPixelSize - fitWidth) / 2;
        var offsetY = (targetPixelSize - fitHeight) / 2;
        var rgba = new byte[targetPixelSize * targetPixelSize * 4];

        var scaleX = (double)fitWidth / content.Width;
        var scaleY = (double)fitHeight / content.Height;
        for (var y = 0; y < fitHeight; y++)
        {
            var sourceY = content.Y + ((y + 0.5) / scaleY) - 0.5;
            for (var x = 0; x < fitWidth; x++)
            {
                var sourceX = content.X + ((x + 0.5) / scaleX) - 0.5;
                var pixel = SampleBilinear(source, sourceX, sourceY);
                var destination = ((offsetY + y) * targetPixelSize + offsetX + x) * 4;
                rgba[destination] = Unpremultiply(pixel.R, pixel.A);
                rgba[destination + 1] = Unpremultiply(pixel.G, pixel.A);
                rgba[destination + 2] = Unpremultiply(pixel.B, pixel.A);
                rgba[destination + 3] = pixel.A;
            }
        }

        return PngWriter.Encode(targetPixelSize, targetPixelSize, rgba);
    }

    private static ContentBounds? FindContentBounds(WicImageData image)
    {
        var minX = image.Width;
        var minY = image.Height;
        var maxX = -1;
        var maxY = -1;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                if (image.Bgra[(y * image.Width + x) * 4 + 3] == 0)
                {
                    continue;
                }

                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        return maxX < 0
            ? null
            : new ContentBounds(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private readonly record struct ContentBounds(int X, int Y, int Width, int Height);

    private static BgraPixel SampleBilinear(WicImageData image, double x, double y)
    {
        var x0 = Math.Clamp((int)Math.Floor(x), 0, image.Width - 1);
        var y0 = Math.Clamp((int)Math.Floor(y), 0, image.Height - 1);
        var x1 = Math.Min(x0 + 1, image.Width - 1);
        var y1 = Math.Min(y0 + 1, image.Height - 1);
        var tx = Math.Clamp(x - x0, 0.0, 1.0);
        var ty = Math.Clamp(y - y0, 0.0, 1.0);

        var top = Mix(Read(image, x0, y0), Read(image, x1, y0), tx);
        var bottom = Mix(Read(image, x0, y1), Read(image, x1, y1), tx);
        return Mix(top, bottom, ty);
    }

    private static BgraPixel Read(WicImageData image, int x, int y)
    {
        var index = (y * image.Width + x) * 4;
        return new BgraPixel(
            image.Bgra[index],
            image.Bgra[index + 1],
            image.Bgra[index + 2],
            image.Bgra[index + 3]);
    }

    private static BgraPixel Mix(BgraPixel a, BgraPixel b, double t) =>
        new(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t),
            (byte)Math.Round(a.A + (b.A - a.A) * t));

    private static byte Unpremultiply(byte value, byte alpha)
    {
        if (alpha == 0)
        {
            return 0;
        }

        if (alpha == 255)
        {
            return value;
        }

        return (byte)Math.Min(255, (value * 255 + alpha / 2) / alpha);
    }

    private readonly record struct BgraPixel(byte B, byte G, byte R, byte A);
}

/// <summary>无第三方依赖的最小 PNG 编码器，输出 8-bit RGBA。</summary>
internal static class PngWriter
{
    private static readonly byte[] Signature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static byte[] Encode(int width, int height, byte[] rgba)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (rgba.Length != checked(width * height * 4))
        {
            throw new ArgumentException("RGBA 缓冲区长度与图像尺寸不匹配。", nameof(rgba));
        }

        using var output = new MemoryStream();
        output.Write(Signature);

        var header = new byte[13];
        WriteUInt32(header, 0, (uint)width);
        WriteUInt32(header, 4, (uint)height);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA
        header[10] = 0; // compression
        header[11] = 0; // filter
        header[12] = 0; // interlace
        WriteChunk(output, "IHDR", header);

        var stride = checked(width * 4);
        var filtered = new byte[checked((stride + 1) * height)];
        for (var y = 0; y < height; y++)
        {
            var destination = y * (stride + 1);
            filtered[destination] = 0; // filter type None
            Buffer.BlockCopy(rgba, y * stride, filtered, destination + 1, stride);
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(filtered);
        }

        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var length = new byte[4];
        WriteUInt32(length, 0, (uint)data.Length);
        stream.Write(length);

        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);

        var crc = Crc32(typeBytes, data);
        var crcBytes = new byte[4];
        WriteUInt32(crcBytes, 0, crc);
        stream.Write(crcBytes);
    }

    private static uint Crc32(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in type)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        foreach (var value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint index = 0; index < table.Length; index++)
        {
            var value = index;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            }

            table[index] = value;
        }

        return table;
    }

    private static void WriteUInt32(Span<byte> destination, int offset, uint value)
    {
        destination[offset] = (byte)(value >> 24);
        destination[offset + 1] = (byte)(value >> 16);
        destination[offset + 2] = (byte)(value >> 8);
        destination[offset + 3] = (byte)value;
    }
}
