namespace LeonWinDock.Core.Apps;

/// <summary>描述应用图标的来源类型。</summary>
public enum AppIconSourceKind
{
    /// <summary>由平台根据应用描述自动推导。</summary>
    Automatic,

    /// <summary>从可执行文件提取。</summary>
    Executable,

    /// <summary>从快捷方式提取。</summary>
    Shortcut,

    /// <summary>从打包应用资源提取。</summary>
    PackagedApplication,

    /// <summary>从自定义图标文件读取。</summary>
    File,

    /// <summary>使用 LeonWinDock 内置图标资源。</summary>
    BuiltIn,
}
