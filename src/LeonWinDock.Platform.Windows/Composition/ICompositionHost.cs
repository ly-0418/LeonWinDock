namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>
/// Windows Composition 宿主的抽象契约：负责把合成视觉树绑定到窗口句柄，
/// 并在解除绑定时释放合成资源。具体实现基于 Windows App SDK 的 Microsoft.UI.Composition。
/// </summary>
public interface ICompositionHost
{
    /// <summary>当前环境是否支持所需合成能力。</summary>
    bool IsSupported { get; }

    /// <summary>把合成目标绑定到指定窗口句柄。</summary>
    void Attach(nint windowHandle);

    /// <summary>解除绑定并释放合成资源。</summary>
    void Detach();
}
