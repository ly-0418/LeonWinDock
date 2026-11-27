namespace LeonWinDock.Core.Apps;

/// <summary>
/// 已解析并规范化的图标资产。字节是不可变 PNG；尺寸是正方形画布边长，
/// 不从 PNG 元数据读取 DPI。
/// </summary>
public sealed record AppIconAsset
{
    /// <summary>编码后的图片字节；v1 为 PNG。</summary>
    public required ReadOnlyMemory<byte> EncodedImage { get; init; }

    /// <summary>编码格式。</summary>
    public required AppIconImageFormat Format { get; init; }

    /// <summary>正方形画布宽度，像素。</summary>
    public required int PixelWidth { get; init; }

    /// <summary>正方形画布高度，像素。</summary>
    public required int PixelHeight { get; init; }

    /// <summary>是否由通用默认图标产生。</summary>
    public bool IsFallback { get; init; }
}
