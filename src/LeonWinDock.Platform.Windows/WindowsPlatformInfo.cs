using System.Runtime.InteropServices;

namespace LeonWinDock.Platform.Windows;

/// <summary>当前 Windows 平台的基础信息，供诊断与兼容性判断使用。</summary>
public static class WindowsPlatformInfo
{
    public static string Describe()
    {
        return $"{RuntimeInformation.OSDescription} | {RuntimeInformation.OSArchitecture} | {RuntimeInformation.ProcessArchitecture}";
    }
}
