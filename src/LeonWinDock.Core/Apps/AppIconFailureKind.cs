namespace LeonWinDock.Core.Apps;

/// <summary>图标提供器的稳定失败分类。</summary>
public enum AppIconFailureKind
{
    /// <summary>请求本身不合法。</summary>
    InvalidRequest = 0,

    /// <summary>来源文件、目录或包不存在。</summary>
    SourceNotFound = 1,

    /// <summary>来源存在但当前进程无权访问。</summary>
    AccessDenied = 2,

    /// <summary>来源存在但没有可提取图标。</summary>
    NoIcon = 3,

    /// <summary>快捷方式无效或无法解析。</summary>
    InvalidShortcut = 4,

    /// <summary>打包应用不存在或无法读取。</summary>
    PackageNotFound = 5,

    /// <summary>图像格式不受支持。</summary>
    UnsupportedFormat = 6,

    /// <summary>图像解码或 PNG 编码失败。</summary>
    DecodeFailed = 7,

    /// <summary>Shell/COM 调用返回失败。</summary>
    ShellFailure = 8,

    /// <summary>请求的像素尺寸超出 v1 上限。</summary>
    TargetTooLarge = 9,

    /// <summary>未分类实现错误。</summary>
    Unknown = 10,
}
