using LeonWinDock.Core.Apps;

namespace LeonWinDock.Core.Tests.Apps;

internal static class AppItemTestData
{
    public static AppItem CreateApp(
        AppItemKind kind = AppItemKind.Win32Application,
        AppItemId? id = null,
        string displayName = "Example App",
        bool isSystemPreset = false)
    {
        var launchKind = CompatibleLaunchKind(kind);
        return new AppItem
        {
            Id = id ?? AppItemId.New(),
            DisplayName = displayName,
            Kind = kind,
            Launch = CreateLaunch(launchKind, DefaultTarget(kind)),
            Icon = new AppIconDescriptor(),
            IsSystemPreset = isSystemPreset,
        };
    }

    public static AppLaunchDescriptor CreateLaunch(
        AppLaunchKind kind,
        string target = @"C:\Apps\Sample.exe",
        IReadOnlyList<string>? arguments = null,
        string? workingDirectory = null) =>
        new()
        {
            Kind = kind,
            Target = target,
            Arguments = arguments ?? [],
            WorkingDirectory = workingDirectory,
        };

    public static AppLaunchKind CompatibleLaunchKind(AppItemKind kind) =>
        kind switch
        {
            AppItemKind.Win32Application => AppLaunchKind.Executable,
            AppItemKind.Shortcut => AppLaunchKind.ShortcutFile,
            AppItemKind.PackagedApplication => AppLaunchKind.PackagedApplication,
            AppItemKind.FileSystemItem => AppLaunchKind.FileSystemItem,
            AppItemKind.BuiltInSystemItem => AppLaunchKind.BuiltInCommand,
            _ => AppLaunchKind.Executable,
        };

    public static AppItemKind CompatibleAppKind(AppLaunchKind launchKind) =>
        launchKind switch
        {
            AppLaunchKind.Executable => AppItemKind.Win32Application,
            AppLaunchKind.ShortcutFile => AppItemKind.Shortcut,
            AppLaunchKind.PackagedApplication => AppItemKind.PackagedApplication,
            AppLaunchKind.FileSystemItem => AppItemKind.FileSystemItem,
            AppLaunchKind.BuiltInCommand => AppItemKind.BuiltInSystemItem,
            _ => AppItemKind.Win32Application,
        };

    public static string DefaultTarget(AppItemKind kind) =>
        kind switch
        {
            AppItemKind.Win32Application => @"C:\Apps\Sample.exe",
            AppItemKind.Shortcut => @"C:\Apps\Sample.lnk",
            AppItemKind.PackagedApplication => "Contoso.Sample_8wekyb3d8bbwe!App",
            AppItemKind.FileSystemItem => @"C:\Files\sample.txt",
            AppItemKind.BuiltInSystemItem => "system.settings",
            _ => @"C:\Apps\Sample.exe",
        };
}
