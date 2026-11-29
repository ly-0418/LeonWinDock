using LeonWinDock.Core.Apps;
using LeonWinDock.Dock;

namespace LeonWinDock.Shell;

/// <summary>
/// Shell 组合根的原型图标绑定。v1 不把 DockItem 持久化模型接成 AppItem，
/// 这里只提供可验证的真实 Win32 应用输入，未提供绑定的项继续显示 glyph。
/// </summary>
internal static class ShellIconBindings
{
    internal sealed record ShellIconPrototypeItem(
        DockIconBinding Binding,
        AppLaunchDescriptor Launch);

    internal static IReadOnlyList<DockIconBinding> CreatePrototype()
        => CreatePrototypeItems()
            .Select(item => item.Binding)
            .ToArray();

    /// <summary>Dock 图标与启动描述的唯一原型来源，避免两套硬编码漂移。</summary>
    internal static IReadOnlyList<ShellIconPrototypeItem> CreatePrototypeItems()
    {
        return
        [
            CreateItem(@"%SystemRoot%\System32\notepad.exe"),
            CreateItem(@"%LOCALAPPDATA%\Microsoft\WindowsApps\mspaint.exe"),
            CreateItem(@"%SystemRoot%\explorer.exe"),
            CreateItem(@"%SystemRoot%\System32\cmd.exe"),
        ];
    }

    internal static AppLaunchDescriptor? ResolveLaunch(
        IReadOnlyList<ShellIconPrototypeItem> prototypes,
        int index)
        => index >= 0 && index < prototypes.Count ? prototypes[index].Launch : null;

    private static ShellIconPrototypeItem CreateItem(string target) =>
        new(
            new DockIconBinding(
                AppItemKind.Win32Application,
                new AppIconDescriptor(),
                target),
            new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.Executable,
                Target = target,
                Arguments = [],
                WorkingDirectory = null,
            });
}
