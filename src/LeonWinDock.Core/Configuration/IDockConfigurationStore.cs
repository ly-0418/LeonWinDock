using LeonWinDock.Core.Apps;

namespace LeonWinDock.Core.Configuration;

/// <summary>
/// Dock 配置持久化抽象。Core 只定义调用契约，不依赖 JSON、文件系统或 Windows 平台。
/// </summary>
public interface IDockConfigurationStore
{
    /// <summary>
    /// 加载当前配置。首次使用、恢复、数据损坏和系统错误必须通过不同的结果状态表达。
    /// </summary>
    Task<DockConfigurationLoadResult> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 保存一个完整配置，并使用乐观并发控制保护 Revision。
    /// 取消操作会抛出 <see cref="OperationCanceledException"/>，不会伪装成普通保存失败。
    /// </summary>
    /// <param name="configuration">要保存的完整配置。</param>
    /// <param name="expectedRevision">
    /// 调用方认为当前磁盘配置的 Revision。存储中没有配置时为 0；只有匹配当前磁盘 Revision 才允许保存。
    /// </param>
    /// <param name="cancellationToken">取消标记。</param>
    Task<DockConfigurationSaveResult> SaveAsync(
        DockConfiguration configuration,
        long expectedRevision,
        CancellationToken cancellationToken = default);
}
