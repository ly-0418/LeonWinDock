using LeonWinDock.Core.Apps;
using Xunit;

namespace LeonWinDock.Core.Tests.Apps;

public sealed class DockConfigurationTests
{
    [Fact]
    public void EmptyConfigurationIsValid()
    {
        var configuration = new DockConfiguration
        {
            Apps = [],
            Entries = [],
        };

        Assert.Empty(DockConfigurationValidator.Validate(configuration));
    }

    [Fact]
    public void EmptyAppsWithNonEmptyEntriesIsRejected()
    {
        var configuration = new DockConfiguration
        {
            Apps = [],
            Entries = [new DockEntry { AppId = AppItemId.New() }],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Single(errors);
        Assert.Equal("ENTRY_APP_ID_MISSING", errors[0].Code);
        Assert.Equal("entries[0].appId", errors[0].FieldPath);
    }

    [Fact]
    public void OrphanAppDefinitionIsValid()
    {
        var app = AppItemTestData.CreateApp();

        var configuration = new DockConfiguration
        {
            Apps = [app],
            Entries = [],
        };

        Assert.Empty(DockConfigurationValidator.Validate(configuration));
    }

    [Fact]
    public void DuplicateAppItemIdIsRejected()
    {
        var id = AppItemId.New();

        var configuration = new DockConfiguration
        {
            Apps =
            [
                AppItemTestData.CreateApp(id: id),
                AppItemTestData.CreateApp(id: id),
            ],
            Entries = [],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Single(errors);
        Assert.Equal("APP_ID_DUPLICATE", errors[0].Code);
        Assert.Equal("apps[1].id", errors[0].FieldPath);
    }

    [Fact]
    public void DanglingEntryIsRejected()
    {
        var app = AppItemTestData.CreateApp();

        var configuration = new DockConfiguration
        {
            Apps = [app],
            Entries = [new DockEntry { AppId = AppItemId.New() }],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Single(errors);
        Assert.Equal("ENTRY_APP_ID_MISSING", errors[0].Code);
        Assert.Equal("entries[0].appId", errors[0].FieldPath);
    }

    [Fact]
    public void DuplicateEntryIsRejected()
    {
        var app = AppItemTestData.CreateApp();

        var configuration = new DockConfiguration
        {
            Apps = [app],
            Entries =
            [
                new DockEntry { AppId = app.Id },
                new DockEntry { AppId = app.Id },
            ],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Single(errors);
        Assert.Equal("ENTRY_APP_ID_DUPLICATE", errors[0].Code);
        Assert.Equal("entries[1].appId", errors[0].FieldPath);
    }

    [Fact]
    public void EmptyEntryAppIdIsRejected()
    {
        var configuration = new DockConfiguration
        {
            Apps = [],
            Entries = [new DockEntry { AppId = default }],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Single(errors);
        Assert.Equal("ENTRY_APP_ID_EMPTY", errors[0].Code);
        Assert.Equal("entries[0].appId", errors[0].FieldPath);
    }

    [Fact]
    public void EntriesOrderIsPreserved()
    {
        var first = AppItemTestData.CreateApp(displayName: "First");
        var second = AppItemTestData.CreateApp(displayName: "Second");
        var third = AppItemTestData.CreateApp(displayName: "Third");
        var entries = new List<DockEntry>
        {
            new() { AppId = second.Id },
            new() { AppId = first.Id },
            new() { AppId = third.Id },
        };

        var configuration = new DockConfiguration
        {
            Apps = [first, second, third],
            Entries = entries,
        };

        Assert.Empty(DockConfigurationValidator.Validate(configuration));
        Assert.Same(entries, configuration.Entries);
        Assert.Equal(second.Id, configuration.Entries[0].AppId);
        Assert.Equal(first.Id, configuration.Entries[1].AppId);
        Assert.Equal(third.Id, configuration.Entries[2].AppId);
    }

    [Fact]
    public void UnsupportedSchemaVersionIsRejected()
    {
        var configuration = new DockConfiguration
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion + 1,
            Apps = [],
            Entries = [],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Single(errors);
        Assert.Equal("SCHEMA_VERSION_UNSUPPORTED", errors[0].Code);
        Assert.Equal("schemaVersion", errors[0].FieldPath);
    }

    [Fact]
    public void NullAppsAreRejected()
    {
        var configuration = new DockConfiguration
        {
            Apps = null!,
            Entries = [],
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Single(errors);
        Assert.Equal("APPS_NULL", errors[0].Code);
        Assert.Equal("apps", errors[0].FieldPath);
    }

    [Fact]
    public void NullEntriesAreRejected()
    {
        var configuration = new DockConfiguration
        {
            Apps = [],
            Entries = null!,
        };

        var errors = DockConfigurationValidator.Validate(configuration);

        Assert.Single(errors);
        Assert.Equal("ENTRIES_NULL", errors[0].Code);
        Assert.Equal("entries", errors[0].FieldPath);
    }
}
