using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Configuration;

public sealed class DockConfigurationStoreValidationTests
{
    public enum InvalidCase
    {
        NullConfiguration,
        EmptyId,
        DuplicateId,
        BlankDisplayName,
        InvalidKind,
        NullLaunch,
        NullArguments,
        NullIcon,
        DanglingEntry,
        DuplicateEntry,
    }

    [Theory]
    [InlineData(InvalidCase.NullConfiguration, "CONFIG_NULL", "$")]
    [InlineData(InvalidCase.EmptyId, "APP_ID_EMPTY", "apps[0].id")]
    [InlineData(InvalidCase.DuplicateId, "APP_ID_DUPLICATE", "apps[1].id")]
    [InlineData(InvalidCase.BlankDisplayName, "APP_DISPLAY_NAME_EMPTY", "apps[0].displayName")]
    [InlineData(InvalidCase.InvalidKind, "APP_KIND_INVALID", "apps[0].kind")]
    [InlineData(InvalidCase.NullLaunch, "APP_LAUNCH_NULL", "apps[0].launch")]
    [InlineData(InvalidCase.NullArguments, "APP_ARGUMENTS_NULL", "apps[0].launch.arguments")]
    [InlineData(InvalidCase.NullIcon, "APP_ICON_NULL", "apps[0].icon")]
    [InlineData(InvalidCase.DanglingEntry, "ENTRY_APP_ID_MISSING", "entries[0].appId")]
    [InlineData(InvalidCase.DuplicateEntry, "ENTRY_APP_ID_DUPLICATE", "entries[1].appId")]
    public async Task SaveRejectsInvalidConfigurationWithoutChangingExistingFile(
        InvalidCase invalidCase,
        string expectedCode,
        string expectedFieldPath)
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var initialSave = await store.SaveAsync(
            ConfigurationTestContext.CreateOrphanAppConfiguration(),
            expectedRevision: 0);
        Assert.Equal(DockConfigurationSaveStatus.Saved, initialSave.Status);

        var originalText = context.ReadConfigurationFile();
        var invalidConfiguration = CreateInvalidConfiguration(invalidCase);

        var result = await store.SaveAsync(invalidConfiguration!, expectedRevision: 1);

        Assert.Equal(DockConfigurationSaveStatus.ValidationFailed, result.Status);
        Assert.Equal(0L, result.Revision);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == expectedCode && error.FieldPath == expectedFieldPath);
        Assert.Equal(originalText, context.ReadConfigurationFile());

        var loaded = await store.LoadAsync();
        Assert.True(loaded.IsSuccess);
        Assert.Equal(1L, loaded.Revision);
    }

    [Fact]
    public async Task SaveRejectsUnsupportedSchemaWithoutChangingExistingFile()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var initialSave = await store.SaveAsync(
            ConfigurationTestContext.CreateEmptyConfiguration(),
            expectedRevision: 0);
        Assert.Equal(DockConfigurationSaveStatus.Saved, initialSave.Status);

        var originalText = context.ReadConfigurationFile();
        var invalidConfiguration = ConfigurationTestContext.CreateEmptyConfiguration() with
        {
            SchemaVersion = 2,
        };

        var result = await store.SaveAsync(invalidConfiguration, expectedRevision: 1);

        Assert.Equal(DockConfigurationSaveStatus.UnsupportedSchemaVersion, result.Status);
        Assert.Empty(result.ValidationErrors);
        Assert.Equal(DockConfigurationStoreErrorCodes.UnsupportedSchema, result.Error!.Code);
        Assert.Equal(originalText, context.ReadConfigurationFile());
    }

    [Fact]
    public async Task ValidationFailureDoesNotCreateFileWhenStoreHasNoConfiguration()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var result = await store.SaveAsync(
            CreateInvalidConfiguration(InvalidCase.EmptyId)!,
            expectedRevision: 0);

        Assert.Equal(DockConfigurationSaveStatus.ValidationFailed, result.Status);
        Assert.False(File.Exists(context.ConfigurationPath));
        Assert.Empty(context.GetTemporaryFiles());
    }

    private static DockConfiguration? CreateInvalidConfiguration(InvalidCase invalidCase)
    {
        var app = ConfigurationTestContext.CreateWin32App(
            ConfigurationTestContext.FirstAppId,
            "Test App");

        return invalidCase switch
        {
            InvalidCase.NullConfiguration => null,

            InvalidCase.EmptyId => new DockConfiguration
            {
                Apps =
                [
                    ConfigurationTestContext.CreateWin32App(new AppItemId(Guid.Empty), "Empty Id"),
                ],
                Entries = [],
            },

            InvalidCase.DuplicateId => new DockConfiguration
            {
                Apps =
                [
                    ConfigurationTestContext.CreateWin32App(ConfigurationTestContext.FirstAppId, "First"),
                    ConfigurationTestContext.CreateWin32App(ConfigurationTestContext.FirstAppId, "Second"),
                ],
                Entries = [],
            },

            InvalidCase.BlankDisplayName => new DockConfiguration
            {
                Apps = [ConfigurationTestContext.CreateWin32App(ConfigurationTestContext.FirstAppId, "   ")],
                Entries = [],
            },

            InvalidCase.InvalidKind => new DockConfiguration
            {
                Apps = [app with { Kind = (AppItemKind)99 }],
                Entries = [],
            },

            InvalidCase.NullLaunch => new DockConfiguration
            {
                Apps = [app with { Launch = null! }],
                Entries = [],
            },

            InvalidCase.NullArguments => new DockConfiguration
            {
                Apps =
                [
                    app with
                    {
                        Launch = new AppLaunchDescriptor
                        {
                            Kind = AppLaunchKind.Executable,
                            Target = @"C:\Apps\test.exe",
                            Arguments = null!,
                        },
                    },
                ],
                Entries = [],
            },

            InvalidCase.NullIcon => new DockConfiguration
            {
                Apps = [app with { Icon = null! }],
                Entries = [],
            },

            InvalidCase.DanglingEntry => new DockConfiguration
            {
                Apps = [app],
                Entries = [new DockEntry { AppId = ConfigurationTestContext.SecondAppId }],
            },

            InvalidCase.DuplicateEntry => new DockConfiguration
            {
                Apps = [app],
                Entries =
                [
                    new DockEntry { AppId = ConfigurationTestContext.FirstAppId },
                    new DockEntry { AppId = ConfigurationTestContext.FirstAppId },
                ],
            },

            _ => throw new ArgumentOutOfRangeException(nameof(invalidCase), invalidCase, null),
        };
    }
}
