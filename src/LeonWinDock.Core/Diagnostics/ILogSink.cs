namespace LeonWinDock.Core.Diagnostics;

/// <summary>日志级别。</summary>
public enum LogLevel
{
    Trace,
    Debug,
    Information,
    Warning,
    Error,
}

/// <summary>日志输出契约，避免 Core 依赖具体日志框架。</summary>
public interface ILogSink
{
    void Write(LogLevel level, string category, string message);
}
