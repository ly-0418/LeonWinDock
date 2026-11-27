namespace LeonWinDock.Core.Apps;

/// <summary>描述 Dock 项目所代表的应用对象类型。</summary>
public enum AppItemKind
{
    /// <summary>具有明确可执行文件目标的桌面程序。</summary>
    Win32Application,

    /// <summary>Shell 快捷方式项，通常对应 .lnk。</summary>
    Shortcut,

    /// <summary>UWP、MSIX 或 Store 包应用。</summary>
    PackagedApplication,

    /// <summary>文件或文件夹，通过 Shell 关联打开。</summary>
    FileSystemItem,

    /// <summary>LeonWinDock 内部受控系统入口。</summary>
    BuiltInSystemItem,
}
