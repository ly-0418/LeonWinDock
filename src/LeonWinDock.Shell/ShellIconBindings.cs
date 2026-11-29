using LeonWinDock.Core.Apps;
using LeonWinDock.Dock;

namespace LeonWinDock.Shell;

/// <summary>
/// Shell 组合根的临时图标绑定。v1 不把 DockItem 持久化模型接成 AppItem，
/// 这里只提供可验证的真实 Win32 应用输入，未提供绑定的项继续显示 glyph。
/// </summary>
internal static class ShellIconBindings
{
    internal static IReadOnlyList<DockIconBinding> CreatePrototype()
    {
        return
        [
            new DockIconBinding(
                AppItemKind.Win32Application,
                new AppIconDescriptor(),
                @"%SystemRoot%\System32\notepad.exe"),
            new DockIconBinding(
                AppItemKind.Win32Application,
                new AppIconDescriptor(),
                @"%LOCALAPPDATA%\Microsoft\WindowsApps\mspaint.exe"),
            new DockIconBinding(
                AppItemKind.Win32Application,
                new AppIconDescriptor(),
                @"%SystemRoot%\explorer.exe"),
            new DockIconBinding(
                AppItemKind.Win32Application,
                new AppIconDescriptor(),
                @"%SystemRoot%\System32\cmd.exe"),
        ];
    }
}
