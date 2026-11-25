using Microsoft.Windows.ApplicationModel.DynamicDependency;

namespace LeonWinDock.Platform.Windows;

/// <summary>
/// 非打包（unpackaged）进程使用 Windows App SDK 前必须显式引导 Windows App Runtime。
/// 本项目的 Composition DispatcherQueue 依赖该运行时，故由平台层统一保证初始化。
/// 该操作是进程级、幂等的；初始化成功后无需在正常退出路径中显式反初始化。
/// </summary>
public static class WindowsAppRuntimeBootstrap
{
    /// <summary>Windows App SDK 2.7 的运行时主次版本号（0x00020007）。</summary>
    public const uint RuntimeVersion = 0x00020007u;

    private static readonly object Gate = new();
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        lock (Gate)
        {
            if (_initialized)
            {
                return;
            }

            if (!Bootstrap.TryInitialize(RuntimeVersion, out int hresult))
            {
                throw new InvalidOperationException(
                    $"Windows App Runtime 2.7 初始化失败（HRESULT 0x{hresult:X8}）。" +
                    "请确认已安装 Windows App Runtime 2.7 并重新运行。");
            }

            _initialized = true;
        }
    }
}
