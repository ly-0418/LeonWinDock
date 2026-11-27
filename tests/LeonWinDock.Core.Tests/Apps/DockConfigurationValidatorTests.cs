using LeonWinDock.Core.Apps;
using Xunit;

namespace LeonWinDock.Core.Tests.Apps;

public sealed class DockConfigurationValidatorTests
{
    [Fact]
    public void NullConfigurationIsRejectedWithoutThrowing()
    {
        var errors = DockConfigurationValidator.Validate(null);

        Assert.Single(errors);
        Assert.Equal("CONFIG_NULL", errors[0].Code);
        Assert.Equal("$", errors[0].FieldPath);
    }

    [Fact]
    public void ValidatorDoesNotModifyInputConfiguration()
    {
        var app = AppItemTestData.CreateApp(displayName: "  Keep Me  ") with
        {
            Icon = new AppIconDescriptor
            {
                Kind = AppIconSourceKind.File,
                Reference = @" C:\Icons\keep.ico ",
            },
        };
        var apps = new List<AppItem> { app };
        var entries = new List<DockEntry> { new() { AppId = app.Id } };
        var configuration = new DockConfiguration
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion + 1,
            Apps = apps,
            Entries = entries,
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.NotEmpty(errors);
        Assert.Same(apps, configuration.Apps);
        Assert.Same(entries, configuration.Entries);
        Assert.Same(app, configuration.Apps[0]);
        Assert.Equal("  Keep Me  ", configuration.Apps[0].DisplayName);
        Assert.Equal(@" C:\Icons\keep.ico ", configuration.Apps[0].Icon.Reference);
        Assert.Equal(app.Id, configuration.Entries[0].AppId);
    }

    [Fact]
    public void MultipleErrorsAreCollectedInDeterministicOrder()
    {
        var id = AppItemId.New();
        var first = AppItemTestData.CreateApp(id: id, displayName: " ");
        var second = AppItemTestData.CreateApp(id: id, displayName: " ");
        var missingId = AppItemId.New();
        var configuration = new DockConfiguration
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion + 1,
            Apps = [first, second],
            Entries =
            [
                new DockEntry { AppId = id },
                new DockEntry { AppId = id },
                new DockEntry { AppId = missingId },
            ],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Equal(
            [
                "SCHEMA_VERSION_UNSUPPORTED|schemaVersion",
                "APP_DISPLAY_NAME_EMPTY|apps[0].displayName",
                "APP_DISPLAY_NAME_EMPTY|apps[1].displayName",
                "APP_ID_DUPLICATE|apps[1].id",
                "ENTRY_APP_ID_DUPLICATE|entries[1].appId",
                "ENTRY_APP_ID_MISSING|entries[2].appId",
            ],
            Format(errors));
    }

    [Fact]
    public void ErrorOrderIsStableAcrossRepeatedValidation()
    {
        var id = AppItemId.New();
        var app = AppItemTestData.CreateApp(id: id, displayName: " ");
        var configuration = new DockConfiguration
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion + 1,
            Apps = [app, app],
            Entries =
            [
                new DockEntry { AppId = id },
                new DockEntry { AppId = id },
                new DockEntry { AppId = AppItemId.New() },
            ],
        };

        var first = Format(DockConfigurationValidator.Validate(configuration));
        var second = Format(DockConfigurationValidator.Validate(configuration));

        Assert.Equal(first, second);
    }

    [Fact]
    public void RelativeAndMissingPathsAreNotChecked()
    {
        var app = AppItemTestData.CreateApp() with
        {
            Launch = AppItemTestData.CreateLaunch(
                AppLaunchKind.Executable,
                target: @"relative\missing\sample.exe",
                workingDirectory: @"relative\missing"),
        };
        var configuration = new DockConfiguration
        {
            Apps = [app],
            Entries = [new DockEntry { AppId = app.Id }],
        };

        Assert.Empty(DockConfigurationValidator.Validate(configuration));
    }

    [Fact]
    public void NullNestedObjectsAreReportedWithoutThrowing()
    {
        var app = AppItemTestData.CreateApp() with
        {
            Launch = null!,
            Icon = null!,
        };
        var configuration = new DockConfiguration
        {
            Apps = [app],
            Entries = [],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Equal(
            [
                "APP_LAUNCH_NULL|apps[0].launch",
                "APP_ICON_NULL|apps[0].icon",
            ],
            Format(errors));
    }

    [Fact]
    public void NullCollectionElementsAreReportedWithoutThrowing()
    {
        var configuration = new DockConfiguration
        {
            Apps = new AppItem[] { null! },
            Entries = new DockEntry[] { null! },
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Equal(
            [
                "APPS_ITEM_NULL|apps[0]",
                "ENTRY_NULL|entries[0]",
            ],
            Format(errors));
    }

    [Fact]
    public void NestedArgumentErrorPathIsPrefixedWithAppIndex()
    {
        var app = AppItemTestData.CreateApp() with
        {
            Launch = AppItemTestData.CreateLaunch(
                AppLaunchKind.Executable,
                arguments: ["first", null!]),
        };
        var configuration = new DockConfiguration
        {
            Apps = [app],
            Entries = [],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Single(errors);
        Assert.Equal("APP_ARGUMENT_NULL", errors[0].Code);
        Assert.Equal("apps[0].launch.arguments[1]", errors[0].FieldPath);
    }

    private static string[] Format(
        IReadOnlyList<DockConfigurationValidationError> errors) =>
        errors.Select(error => $"{error.Code}|{error.FieldPath}").ToArray();
}
