using LeonWinDock.Core.Apps;

namespace LeonWinDock.Shell.Tests.Configuration;

internal static class TestConfigurationFactory
{
    public static readonly AppItemId FirstAppId =
        new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));

    public static readonly AppItemId SecondAppId =
        new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));

    public static DockConfiguration Empty() =>
        new()
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion,
            Apps = [],
            Entries = [],
        };

    public static DockConfiguration AddApp(
        DockConfiguration configuration,
        AppItemId id,
        string displayName,
        IReadOnlyList<string>? arguments = null) =>
        new()
        {
            SchemaVersion = configuration.SchemaVersion,
            Apps =
            [
                .. configuration.Apps,
                CreateApp(id, displayName, arguments),
            ],
            Entries = [.. configuration.Entries],
        };

    public static DockConfiguration WithOneApp(
        string displayName = "Test App",
        IReadOnlyList<string>? arguments = null) =>
        new()
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion,
            Apps =
            [
                CreateApp(FirstAppId, displayName, arguments),
            ],
            Entries = [],
        };

    public static DockConfiguration WithTwoApps() =>
        new()
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion,
            Apps =
            [
                CreateApp(FirstAppId, "First"),
                CreateApp(SecondAppId, "Second"),
            ],
            Entries =
            [
                new DockEntry { AppId = SecondAppId },
                new DockEntry { AppId = FirstAppId },
            ],
        };

    public static DockConfiguration WithInvalidAppId() =>
        new()
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion,
            Apps =
            [
                CreateApp(new AppItemId(Guid.Empty), "Invalid Id"),
            ],
            Entries = [],
        };

    public static AppItem CreateApp(
        AppItemId id,
        string displayName,
        IReadOnlyList<string>? arguments = null) =>
        new()
        {
            Id = id,
            DisplayName = displayName,
            Kind = AppItemKind.Win32Application,
            Launch = new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.Executable,
                Target = @"C:\Apps\test.exe",
                Arguments = arguments ?? [],
            },
            Icon = new AppIconDescriptor(),
        };
}
