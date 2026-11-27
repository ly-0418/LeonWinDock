namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>设备丢失通知；由 renderer 在第一个失败 HRESULT 上触发一次。</summary>
public sealed class CompositionDeviceLostEventArgs : EventArgs
{
    public required int Generation { get; init; }

    public required int HResult { get; init; }

    public required string Operation { get; init; }
}
