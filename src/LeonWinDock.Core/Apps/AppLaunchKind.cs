namespace LeonWinDock.Core.Apps;

/// <summary>描述应用的启动方式，而不是重复描述应用对象类型。</summary>
public enum AppLaunchKind
{
    /// <summary>通过受控进程 API 启动可执行文件。</summary>
    Executable,

    /// <summary>通过 Shell 启动快捷方式文件。</summary>
    ShortcutFile,

    /// <summary>通过包激活机制启动打包应用。</summary>
    PackagedApplication,

    /// <summary>通过 Shell 关联打开文件或文件夹。</summary>
    FileSystemItem,

    /// <summary>执行 LeonWinDock 受控内置命令。</summary>
    BuiltInCommand,
}
