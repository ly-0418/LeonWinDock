namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>
/// D3D/D2D 设备丢失或重置。调用方应把图标节点退回 glyph，释放旧 renderer，
/// 再从平台 PNG 缓存重建。
/// </summary>
public sealed class CompositionDeviceLostException : Exception
{
    public CompositionDeviceLostException(
        string message,
        int hresult,
        bool isReset = false,
        string? operation = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        HResult = hresult;
        IsReset = isReset;
        Operation = operation;
    }

    public bool IsReset { get; }

    public string? Operation { get; }

    public static bool IsDeviceLostHResult(int hresult) =>
        hresult is unchecked((int)0x887A0005) or unchecked((int)0x887A0006);

    public static bool IsResetHResult(int hresult) =>
        hresult == unchecked((int)0x887A0006);
}
