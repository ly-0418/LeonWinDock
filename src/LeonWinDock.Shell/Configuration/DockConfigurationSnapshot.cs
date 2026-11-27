using LeonWinDock.Core.Apps;

namespace LeonWinDock.Shell.Configuration;

/// <summary>
/// Shell 配置状态的防御性复制。Stage 3.4.2 的集合类型是 IReadOnlyList，但底层仍可能是可变集合；
/// 因此 Shell 在保存前和对外发布状态前都复制一份，避免调用方修改集合影响协调器状态。
/// </summary>
internal static class DockConfigurationSnapshot
{
    internal static DockConfiguration CreateEmpty() =>
        new()
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion,
            Apps = [],
            Entries = [],
        };

    internal static DockConfiguration? Clone(DockConfiguration? configuration)
    {
        if (configuration is null)
        {
            return null;
        }

        var apps = configuration.Apps is null
            ? null!
            : configuration.Apps.Select(CloneApp).ToArray();
        var entries = configuration.Entries is null
            ? null!
            : configuration.Entries.Select(CloneEntry).ToArray();

        return new DockConfiguration
        {
            SchemaVersion = configuration.SchemaVersion,
            Apps = apps,
            Entries = entries,
        };
    }

    private static AppItem CloneApp(AppItem app)
    {
        if (app is null)
        {
            return null!;
        }

        var launch = app.Launch is null
            ? null!
            : new AppLaunchDescriptor
            {
                Kind = app.Launch.Kind,
                Target = app.Launch.Target,
                Arguments = app.Launch.Arguments is null
                    ? null!
                    : app.Launch.Arguments.ToArray(),
                WorkingDirectory = app.Launch.WorkingDirectory,
            };
        var icon = app.Icon is null
            ? null!
            : new AppIconDescriptor
            {
                Kind = app.Icon.Kind,
                Reference = app.Icon.Reference,
            };

        return new AppItem
        {
            Id = app.Id,
            DisplayName = app.DisplayName,
            Kind = app.Kind,
            Launch = launch,
            Icon = icon,
            IsSystemPreset = app.IsSystemPreset,
        };
    }

    private static DockEntry CloneEntry(DockEntry entry)
    {
        if (entry is null)
        {
            return null!;
        }

        return new DockEntry { AppId = entry.AppId };
    }
}
