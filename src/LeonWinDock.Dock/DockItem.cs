namespace LeonWinDock.Dock;

/// <summary>
/// 单个 Dock 项目的数据描述。只承载标识与展示信息，不引用任何视觉或 Win32 对象；
/// 后续接入真实应用时由应用枚举服务填充，本阶段使用占位数据。
/// </summary>
/// <param name="Id">项目唯一标识，在项目列表内保持稳定。</param>
/// <param name="Title">展示名称，供提示与诊断使用。</param>
public sealed record DockItem(string Id, string Title)
{
    /// <summary>创建一个占位项目。</summary>
    public static DockItem CreatePlaceholder(int index) => new($"placeholder-{index + 1:00}", $"占位项 {index + 1}");
}
