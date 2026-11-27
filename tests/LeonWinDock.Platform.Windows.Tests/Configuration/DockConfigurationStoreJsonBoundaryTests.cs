using System.Text.Json;
using System.Text.Json.Nodes;
using LeonWinDock.Core.Configuration;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Configuration;

public sealed class DockConfigurationStoreJsonBoundaryTests
{
    private const string ValidAppId = "11111111-1111-1111-1111-111111111111";

    [Fact]
    public async Task EmptyFileIsInvalidJson()
    {
        using var context = new ConfigurationTestContext();
        context.WriteConfigurationFile(string.Empty);

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, result.Error!.Code);
    }

    [Fact]
    public async Task TruncatedJsonIsInvalidJson()
    {
        using var context = new ConfigurationTestContext();
        context.WriteConfigurationFile("{\"envelopeVersion\":1");

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, result.Error!.Code);
    }

    [Fact]
    public async Task IllegalJsonIsInvalidJson()
    {
        using var context = new ConfigurationTestContext();
        context.WriteConfigurationFile("{ this is not json }");

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, result.Error!.Code);
    }

    [Fact]
    public async Task RootNullIsInvalidData()
    {
        using var context = new ConfigurationTestContext();
        context.WriteConfigurationFile("null");

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidData, result.Error!.Code);
    }

    [Fact]
    public async Task MissingEnvelopeVersionIsInvalidData()
    {
        using var context = new ConfigurationTestContext();
        var root = CreateEnvelopeNode(
            CreateValidConfigurationNode(),
            includeEnvelopeVersion: false);
        context.WriteConfigurationFile(root.ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidData, result.Error!.Code);
    }

    [Fact]
    public async Task MissingRevisionIsInvalidData()
    {
        using var context = new ConfigurationTestContext();
        var root = CreateEnvelopeNode(
            CreateValidConfigurationNode(),
            includeRevision: false);
        context.WriteConfigurationFile(root.ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidData, result.Error!.Code);
    }

    [Fact]
    public async Task NegativeRevisionIsInvalid()
    {
        using var context = new ConfigurationTestContext();
        var root = CreateEnvelopeNode(CreateValidConfigurationNode(), revision: -1);
        context.WriteConfigurationFile(root.ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.RevisionInvalid, result.Error!.Code);
    }

    [Fact]
    public async Task MissingConfigurationIsInvalidData()
    {
        using var context = new ConfigurationTestContext();
        var root = CreateEnvelopeNode(configuration: null, includeConfiguration: false);
        context.WriteConfigurationFile(root.ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidData, result.Error!.Code);
    }

    [Fact]
    public async Task NullConfigurationIsInvalidData()
    {
        using var context = new ConfigurationTestContext();
        var root = CreateEnvelopeNode(configuration: null);
        context.WriteConfigurationFile(root.ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidData, result.Error!.Code);
    }

    [Fact]
    public async Task MissingAppsIsRejectedByConfigurationValidator()
    {
        using var context = new ConfigurationTestContext();
        var configuration = CreateValidConfigurationNode();
        configuration.Remove("apps");
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidData, result.Error!.Code);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APPS_NULL" && error.FieldPath == "apps");
    }

    [Fact]
    public async Task NullAppsIsRejectedByConfigurationValidator()
    {
        using var context = new ConfigurationTestContext();
        var configuration = CreateValidConfigurationNode();
        configuration["apps"] = null;
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APPS_NULL" && error.FieldPath == "apps");
    }

    [Fact]
    public async Task NullEntriesIsRejectedByConfigurationValidator()
    {
        using var context = new ConfigurationTestContext();
        var configuration = CreateValidConfigurationNode();
        configuration["entries"] = null;
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "ENTRIES_NULL" && error.FieldPath == "entries");
    }

    [Fact]
    public async Task MalformedAppItemIdIsInvalidJson()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode();
        app["id"] = "not-a-guid";
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, result.Error!.Code);
    }

    [Fact]
    public async Task ObjectAppItemIdIsInvalidJson()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode();
        app["id"] = new JsonObject { ["value"] = ValidAppId };
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, result.Error!.Code);
    }

    [Fact]
    public async Task EmptyAppItemIdReachesCoreValidator()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode(id: Guid.Empty.ToString("D"));
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APP_ID_EMPTY" && error.FieldPath == "apps[0].id");
    }

    [Fact]
    public async Task MissingRequiredAppIdIsInvalidJson()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode();
        app.Remove("id");
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, result.Error!.Code);
    }

    [Fact]
    public async Task InvalidEnumValueIsInvalidJson()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode(kind: "BogusKind");
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, result.Error!.Code);
    }

    [Fact]
    public async Task NullArgumentsReachesCoreValidator()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode();
        app["launch"]!.AsObject()["arguments"] = null;
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APP_ARGUMENTS_NULL" &&
                     error.FieldPath == "apps[0].launch.arguments");
    }

    [Fact]
    public async Task NullArgumentElementReachesCoreValidator()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode();
        var arguments = app["launch"]!.AsObject()["arguments"]!.AsArray();
        arguments.Add((JsonNode?)null);
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APP_ARGUMENT_NULL" &&
                     error.FieldPath == "apps[0].launch.arguments[0]");
    }

    [Fact]
    public async Task NullLaunchReachesCoreValidator()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode();
        app["launch"] = null;
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APP_LAUNCH_NULL" && error.FieldPath == "apps[0].launch");
    }

    [Fact]
    public async Task NullIconReachesCoreValidator()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode();
        app["icon"] = null;
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APP_ICON_NULL" && error.FieldPath == "apps[0].icon");
    }

    [Fact]
    public async Task NullDisplayNameAndTargetReachCoreValidator()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode();
        app["displayName"] = null;
        app["launch"]!.AsObject()["target"] = null;
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APP_DISPLAY_NAME_EMPTY" &&
                     error.FieldPath == "apps[0].displayName");
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APP_TARGET_EMPTY" &&
                     error.FieldPath == "apps[0].launch.target");
    }

    [Fact]
    public async Task NullAppItemElementIsRejectedSafely()
    {
        using var context = new ConfigurationTestContext();
        var configuration = CreateValidConfigurationNode();
        configuration["apps"] = new JsonArray((JsonNode?)null);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "APPS_ITEM_NULL" && error.FieldPath == "apps[0]");
    }

    [Fact]
    public async Task NullEntryElementIsRejectedSafely()
    {
        using var context = new ConfigurationTestContext();
        var configuration = CreateValidConfigurationNode();
        configuration["entries"] = new JsonArray((JsonNode?)null);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Contains(
            result.ValidationErrors,
            error => error.Code == "ENTRY_NULL" && error.FieldPath == "entries[0]");
    }

    [Fact]
    public async Task UnsupportedEnvelopeVersionIsReportedSeparately()
    {
        using var context = new ConfigurationTestContext();
        var root = CreateEnvelopeNode(CreateValidConfigurationNode(), envelopeVersion: 2);
        context.WriteConfigurationFile(root.ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.UnsupportedEnvelopeVersion, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.UnsupportedEnvelope, result.Error!.Code);
    }

    [Fact]
    public async Task UnsupportedSchemaVersionIsReportedSeparately()
    {
        using var context = new ConfigurationTestContext();
        var configuration = CreateValidConfigurationNode(schemaVersion: 2);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.UnsupportedSchemaVersion, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.UnsupportedSchema, result.Error!.Code);
    }

    [Fact]
    public async Task UnknownRootFieldIsRejected()
    {
        using var context = new ConfigurationTestContext();
        var root = CreateEnvelopeNode(CreateValidConfigurationNode());
        root["extra"] = "not allowed";
        context.WriteConfigurationFile(root.ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, result.Error!.Code);
    }

    [Fact]
    public async Task UnknownAppFieldIsRejected()
    {
        using var context = new ConfigurationTestContext();
        var app = CreateAppNode();
        app["isPinned"] = true;
        var configuration = CreateValidConfigurationNode(app);
        context.WriteConfigurationFile(CreateEnvelopeNode(configuration).ToJsonString());

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, result.Error!.Code);
    }

    private static JsonObject CreateEnvelopeNode(
        JsonNode? configuration,
        int? envelopeVersion = 1,
        long? revision = 2,
        bool includeConfiguration = true,
        bool includeEnvelopeVersion = true,
        bool includeRevision = true)
    {
        var root = new JsonObject();

        if (includeEnvelopeVersion)
        {
            root["envelopeVersion"] = JsonValue.Create(envelopeVersion);
        }

        if (includeRevision)
        {
            root["revision"] = JsonValue.Create(revision);
        }

        if (includeConfiguration)
        {
            root["configuration"] = configuration;
        }

        return root;
    }

    private static JsonObject CreateValidConfigurationNode(
        JsonObject? app = null,
        int schemaVersion = 1)
    {
        var configuration = new JsonObject
        {
            ["schemaVersion"] = JsonValue.Create(schemaVersion),
            ["apps"] = new JsonArray(app ?? CreateAppNode()),
            ["entries"] = new JsonArray(),
        };

        return configuration;
    }

    private static JsonObject CreateAppNode(
        string id = ValidAppId,
        string displayName = "Test App",
        string kind = "Win32Application",
        string launchKind = "Executable",
        string target = @"C:\Apps\test.exe")
    {
        return new JsonObject
        {
            ["id"] = id,
            ["displayName"] = displayName,
            ["kind"] = kind,
            ["launch"] = new JsonObject
            {
                ["kind"] = launchKind,
                ["target"] = target,
                ["arguments"] = new JsonArray(),
                ["workingDirectory"] = null,
            },
            ["icon"] = new JsonObject
            {
                ["kind"] = "Automatic",
                ["reference"] = null,
            },
            ["isSystemPreset"] = false,
        };
    }
}
