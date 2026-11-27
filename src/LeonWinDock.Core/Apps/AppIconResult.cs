namespace LeonWinDock.Core.Apps;

/// <summary>
/// 图标请求结果。成功与失败互斥；实现必须保证 <see cref="Asset"/> 与
/// <see cref="Failure"/> 恰好有一个非空。
/// </summary>
public sealed record AppIconResult
{
    /// <summary>成功时的资产；失败时为 null。</summary>
    public AppIconAsset? Asset { get; init; }

    /// <summary>失败时的结构化失败；成功时为 null。</summary>
    public AppIconFailure? Failure { get; init; }

    /// <summary>是否成功。</summary>
    public bool IsSuccess => Asset is not null;
}
