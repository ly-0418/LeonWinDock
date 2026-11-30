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
        AppLaunchDescriptor Launch)
    {
        /// <summary>展示名称，供诊断与后续 DockItem 映射；不参与图标绑定。</summary>
        public string Title { get; init; } = string.Empty;
    }

    internal static IReadOnlyList<DockIconBinding> CreatePrototype()
        => CreatePrototypeItems()
            .Select(item => item.Binding)
            .ToArray();

    /// <summary>Dock 图标与启动描述的唯一原型来源，避免两套硬编码漂移。</summary>
    internal static IReadOnlyList<ShellIconPrototypeItem> CreatePrototypeItems()
    {
        return
        [
            CreatePackageItem(
                @"%SystemRoot%\System32\notepad.exe",
                "Microsoft.WindowsNotepad_8wekyb3d8bbwe!App"),
            CreatePackageItem(
                @"%LOCALAPPDATA%\Microsoft\WindowsApps\mspaint.exe",
                "Microsoft.Paint_8wekyb3d8bbwe!App"),
            CreateWin32Item(@"%SystemRoot%\explorer.exe"),
            CreatePackageItem(
                @"%LOCALAPPDATA%\Microsoft\WindowsApps\wt.exe",
                "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App",
                title: "终端",
                arguments: ["-p", "PowerShell"]),
        ];
    }

    internal static AppLaunchDescriptor? ResolveLaunch(
        IReadOnlyList<ShellIconPrototypeItem> prototypes,
        int index)
        => index >= 0 && index < prototypes.Count ? prototypes[index].Launch : null;

    private static ShellIconPrototypeItem CreateWin32Item(string target) =>
        CreateItem(target, AppItemKind.Win32Application, new AppIconDescriptor());

    private static ShellIconPrototypeItem CreatePackageItem(
        string target,
        string aumid,
        string title = "",
        IReadOnlyList<string>? arguments = null) =>
        CreateItem(
            target,
            AppItemKind.PackagedApplication,
            new AppIconDescriptor
            {
                Kind = AppIconSourceKind.PackagedApplication,
                Reference = aumid,
            },
            title,
            arguments);

    private static ShellIconPrototypeItem CreateItem(
        string target,
        AppItemKind itemKind,
        AppIconDescriptor icon,
        string title = "",
        IReadOnlyList<string>? arguments = null) =>
        new(
            new DockIconBinding(itemKind, icon, target),
            new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.Executable,
                Target = target,
                Arguments = arguments ?? [],
                WorkingDirectory = null,
            })
        {
            Title = title,
        };
}
