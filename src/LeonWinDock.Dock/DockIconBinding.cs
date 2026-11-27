using LeonWinDock.Core.Apps;

namespace LeonWinDock.Dock;

/// <summary>
/// Dock 视觉项所需的图标输入抽象。它不引用 AppItem/DockItem 的展示字段，
/// 只把 provider 需要的类型、来源描述和启动目标传给 presenter。
/// </summary>
public sealed record DockIconBinding(
    AppItemKind ItemKind,
    AppIconDescriptor Icon,
    string LaunchTarget);
