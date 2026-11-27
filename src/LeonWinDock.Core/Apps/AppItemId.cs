namespace LeonWinDock.Core.Apps;

/// <summary>
/// 应用的稳定业务身份，包装一个 <see cref="Guid"/>。
/// 空 Guid 可以由对象构造，但不是合法身份，必须由验证器拒绝。
/// </summary>
public readonly record struct AppItemId(Guid Value)
{
    /// <summary>创建一个新的随机应用身份。</summary>
    public static AppItemId New() => new(Guid.NewGuid());

    /// <summary>指示该身份是否为空 Guid。</summary>
    public bool IsEmpty => Value == Guid.Empty;

    /// <inheritdoc />
    public override string ToString() => Value.ToString("D");
}
