namespace LeonWinDock.Core.Configuration;

/// <summary>
/// 配置读写抽象。Core 只定义契约，具体持久化由 Platform.Windows 或上层实现。
/// Dock、TopBar 不得直接读写配置文件。
/// </summary>
public interface IAppSettingsStore
{
    Task<T?> ReadAsync<T>(string section, CancellationToken cancellationToken = default);

    Task WriteAsync<T>(string section, T value, CancellationToken cancellationToken = default);
}
