namespace LeonWinDock.Core.Apps;

/// <summary>启动失败的稳定分类；命名风格与 <see cref="AppIconFailureKind"/> 对齐。</summary>
public enum AppLaunchFailureKind
{
    /// <summary>请求结构不合法，未进入平台调用。</summary>
    InvalidRequest = 0,

    /// <summary>目标文件、目录或包不存在。</summary>
    SourceNotFound = 1,

    /// <summary>目标存在但当前进程无权访问。</summary>
    AccessDenied = 2,

    /// <summary>可执行文件格式或机器类型不受支持。</summary>
    InvalidExecutable = 3,

    /// <summary>快捷方式格式错误；当前 1155 不归入此分类。</summary>
    InvalidShortcut = 4,

    /// <summary>打包应用不存在或无法读取。</summary>
    PackageNotFound = 5,

    /// <summary>当前明确不支持的启动方式。</summary>
    Unsupported = 6,

    /// <summary>Shell 调用返回失败。</summary>
    ShellFailure = 7,

    /// <summary>进程创建阶段失败。</summary>
    ProcessStartFailed = 8,

    /// <summary>COM 初始化、创建或线程模型失败。</summary>
    ComFailure = 9,

    /// <summary>未分类实现错误。</summary>
    Unknown = 10,
}
