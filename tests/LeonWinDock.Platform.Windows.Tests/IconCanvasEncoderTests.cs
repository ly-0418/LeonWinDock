using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests;

public sealed class IconCanvasEncoderTests
{
    [Fact]
    public void SyntheticRedRoundTripsThroughProviderEncodingAndRendererDecoding()
    {
        var png = IconCanvasEncoder.CreatePng(Solid(64, 64, 255, 0, 0, 255), 64);

        using var decoded = WicInterop.DecodePng(png);
        var pixel = CenterPixel(decoded.Data);
        Assert.Equal(new Rgba(255, 0, 0, 255), pixel);

        var bounds = FindOpaqueBounds(decoded.Data);
        Assert.InRange(bounds.MaxEdge / 64.0, 0.78, 0.82);
        Assert.InRange(Math.Abs(bounds.CenterX - 31.5), 0.0, 1.0);
        Assert.InRange(Math.Abs(bounds.CenterY - 31.5), 0.0, 1.0);
    }

    [Fact]
    public void SyntheticBlueRoundTripsThroughProviderEncodingAndRendererDecoding()
    {
        var png = IconCanvasEncoder.CreatePng(Solid(64, 64, 0, 0, 255, 255), 64);

        using var decoded = WicInterop.DecodePng(png);
        var pixel = CenterPixel(decoded.Data);
        Assert.Equal(new Rgba(0, 0, 255, 255), pixel);

        var bounds = FindOpaqueBounds(decoded.Data);
        Assert.InRange(bounds.MaxEdge / 64.0, 0.78, 0.82);
    }

    [Fact]
    public void TransparentMarginIsTrimmedBeforeEightyPercentNormalization()
    {
        var source = new byte[64 * 64 * 4];
        FillRect(source, 64, 4, 8, 16, 16, 0, 255, 0, 255);

        var png = IconCanvasEncoder.CreatePng(new WicImageData(64, 64, source), 64);
        using var decoded = WicInterop.DecodePng(png);

        var bounds = FindOpaqueBounds(decoded.Data);
        Assert.InRange(bounds.MaxEdge / 64.0, 0.78, 0.82);
        Assert.InRange(Math.Abs(bounds.CenterX - 31.5), 0.0, 1.0);
        Assert.InRange(Math.Abs(bounds.CenterY - 31.5), 0.0, 1.0);
    }

    [Fact]
    public void FullBleedContentStillUsesEightyPercentLongEdge()
    {
        var png = IconCanvasEncoder.CreatePng(Solid(64, 64, 255, 0, 0, 255), 64);
        using var decoded = WicInterop.DecodePng(png);

        var bounds = FindOpaqueBounds(decoded.Data);
        Assert.InRange(bounds.MaxEdge / 64.0, 0.78, 0.82);
    }

    [Fact]
    public void WideContentUsesLongEdgeAtEightyPercentAndStaysCentered()
    {
        var source = new byte[64 * 64 * 4];
        FillRect(source, 64, 16, 24, 32, 16, 255, 0, 0, 255);

        var png = IconCanvasEncoder.CreatePng(new WicImageData(64, 64, source), 64);
        using var decoded = WicInterop.DecodePng(png);

        var bounds = FindOpaqueBounds(decoded.Data);
        Assert.InRange(bounds.Width / 64.0, 0.78, 0.82);
        Assert.InRange(bounds.Height / 64.0, 0.38, 0.44);
        Assert.InRange(Math.Abs(bounds.CenterX - 31.5), 0.0, 1.0);
        Assert.InRange(Math.Abs(bounds.CenterY - 31.5), 0.0, 1.0);
    }

    [Fact]
    public void RendererDecoderBoundaryPreservesKnownRedPng()
    {
        var png = PngWriter.Encode(64, 64, SolidRgba(64, 64, 255, 0, 0, 255));
        using var decoded = WicInterop.DecodePng(png);
        Assert.Equal(new Rgba(255, 0, 0, 255), CenterPixel(decoded.Data));
    }

    [Fact]
    public void EmptyTransparentSourceRemainsTransparentWithoutThrowing()
    {
        var png = IconCanvasEncoder.CreatePng(new WicImageData(32, 32, new byte[32 * 32 * 4]), 32);
        using var decoded = WicInterop.DecodePng(png);
        Assert.Equal(0, FindOpaqueBounds(decoded.Data).Width);
    }

    private static WicImageData Solid(int width, int height, byte r, byte g, byte b, byte a)
    {
        var bgra = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            bgra[i * 4] = b;
            bgra[i * 4 + 1] = g;
            bgra[i * 4 + 2] = r;
            bgra[i * 4 + 3] = a;
        }

        return new WicImageData(width, height, bgra);
    }

    private static void FillRect(
        byte[] bgra,
        int strideWidth,
        int x,
        int y,
        int width,
        int height,
        byte r,
        byte g,
        byte b,
        byte a)
    {
        for (var row = y; row < y + height; row++)
        {
            for (var column = x; column < x + width; column++)
            {
                var index = (row * strideWidth + column) * 4;
                bgra[index] = b;
                bgra[index + 1] = g;
                bgra[index + 2] = r;
                bgra[index + 3] = a;
            }
        }
    }

    private static byte[] SolidRgba(int width, int height, byte r, byte g, byte b, byte a)
    {
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            rgba[i * 4] = r;
            rgba[i * 4 + 1] = g;
            rgba[i * 4 + 2] = b;
            rgba[i * 4 + 3] = a;
        }

        return rgba;
    }

    private static Rgba CenterPixel(WicImageData image) =>
        PixelAt(image, image.Width / 2, image.Height / 2);

    private static Rgba PixelAt(WicImageData image, int x, int y)
    {
        var index = (y * image.Width + x) * 4;
        return Pixel(image.Bgra, index);
    }

    private static Rgba Pixel(byte[] bgra, int index)
    {
        var alpha = bgra[index + 3];
        return alpha == 255
            ? new Rgba(bgra[index + 2], bgra[index + 1], bgra[index], alpha)
            : new Rgba(
                Unpremultiply(bgra[index + 2], alpha),
                Unpremultiply(bgra[index + 1], alpha),
                Unpremultiply(bgra[index], alpha),
                alpha);
    }

    private static byte Unpremultiply(byte value, byte alpha) =>
        alpha == 0 ? (byte)0 : (byte)Math.Min(255, (value * 255 + alpha / 2) / alpha);

    private static Bounds FindOpaqueBounds(WicImageData image)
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
            ? new Bounds(0, 0, 0, 0)
            : new Bounds(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private readonly record struct Rgba(byte R, byte G, byte B, byte A);

    private readonly record struct Bounds(int X, int Y, int Width, int Height)
    {
        internal int MaxEdge => Math.Max(Width, Height);
        internal double CenterX => X + (Width - 1) / 2.0;
        internal double CenterY => Y + (Height - 1) / 2.0;
    }
}
