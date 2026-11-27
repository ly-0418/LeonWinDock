using System.Text.Json;
using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;
using LeonWinDock.Platform.Windows.Configuration;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Configuration;

public sealed class DockConfigurationStoreRoundTripTests
{
    private static readonly string[] ExpectedArguments =
        ["--profile", "", @"C:\Path With Space"];

    [Fact]
    public async Task LoadMissingConfigurationReturnsNotFound()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var result = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.NotFound, result.Status);
        Assert.Null(result.Configuration);
        Assert.Equal(0L, result.Revision);
        Assert.Null(result.Error);
        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task FirstSaveUsesRevisionOneAndCanBeLoaded()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();
        var configuration = ConfigurationTestContext.CreateEmptyConfiguration();

        var saveResult = await store.SaveAsync(configuration, expectedRevision: 0);

        Assert.Equal(DockConfigurationSaveStatus.Saved, saveResult.Status);
        Assert.Equal(1L, saveResult.Revision);
        Assert.True(saveResult.IsSuccess);
        Assert.True(File.Exists(context.ConfigurationPath));
        Assert.False(File.Exists(context.BackupPath));

        var loadResult = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Loaded, loadResult.Status);
        Assert.Equal(1L, loadResult.Revision);
        Assert.NotNull(loadResult.Configuration);
        Assert.Empty(loadResult.Configuration!.Apps);
        Assert.Empty(loadResult.Configuration.Entries);
        Assert.Empty(loadResult.ValidationErrors);
        Assert.Null(loadResult.Error);
    }

    [Fact]
    public async Task RoundTripPreservesAppsEntriesArgumentsIconAndMetadata()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();
        var configuration = ConfigurationTestContext.CreateTwoAppConfiguration();

        var saveResult = await store.SaveAsync(configuration, expectedRevision: 0);
        var loadResult = await store.LoadAsync();

        Assert.Equal(DockConfigurationSaveStatus.Saved, saveResult.Status);
        Assert.Equal(DockConfigurationLoadStatus.Loaded, loadResult.Status);
        Assert.Equal(1L, loadResult.Revision);

        Assert.NotNull(loadResult.Configuration);
        var loaded = loadResult.Configuration!;
        Assert.Equal(2, loaded.Apps.Count);
        Assert.Equal(2, loaded.Entries.Count);

        var first = loaded.Apps[0];
        Assert.Equal(ConfigurationTestContext.FirstAppId, first.Id);
        Assert.Equal("  Visual Studio Code  ", first.DisplayName);
        Assert.Equal(AppItemKind.Win32Application, first.Kind);
        Assert.Equal(AppLaunchKind.Executable, first.Launch.Kind);
        Assert.Equal(@"C:\Apps\test.exe", first.Launch.Target);
        Assert.Equal(ExpectedArguments, first.Launch.Arguments);
        Assert.Equal(@"C:\Apps", first.Launch.WorkingDirectory);
        Assert.Equal(AppIconSourceKind.File, first.Icon.Kind);
        Assert.Equal(@"C:\Icons\code.png", first.Icon.Reference);
        Assert.True(first.IsSystemPreset);

        var second = loaded.Apps[1];
        Assert.Equal(ConfigurationTestContext.SecondAppId, second.Id);
        Assert.Equal(AppItemKind.Shortcut, second.Kind);
        Assert.Equal(AppLaunchKind.ShortcutFile, second.Launch.Kind);
        Assert.Empty(second.Launch.Arguments);
        Assert.Equal(AppIconSourceKind.Automatic, second.Icon.Kind);
        Assert.Null(second.Icon.Reference);
        Assert.False(second.IsSystemPreset);

        Assert.Equal(ConfigurationTestContext.SecondAppId, loaded.Entries[0].AppId);
        Assert.Equal(ConfigurationTestContext.FirstAppId, loaded.Entries[1].AppId);
    }

    [Fact]
    public async Task EmptyAndOrphanConfigurationsRoundTripWithoutLosingDefinitions()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var emptySave = await store.SaveAsync(
            ConfigurationTestContext.CreateEmptyConfiguration(),
            expectedRevision: 0);
        Assert.Equal(DockConfigurationSaveStatus.Saved, emptySave.Status);
        Assert.Equal(1L, emptySave.Revision);

        var orphanSave = await store.SaveAsync(
            ConfigurationTestContext.CreateOrphanAppConfiguration(),
            expectedRevision: 1);
        Assert.Equal(DockConfigurationSaveStatus.Saved, orphanSave.Status);
        Assert.Equal(2L, orphanSave.Revision);

        var loadResult = await store.LoadAsync();
        Assert.NotNull(loadResult.Configuration);
        var loaded = loadResult.Configuration!;

        Assert.Equal(2L, loadResult.Revision);
        Assert.Single(loaded.Apps);
        Assert.Equal(ConfigurationTestContext.FirstAppId, loaded.Apps[0].Id);
        Assert.Empty(loaded.Entries);
    }

    [Fact]
    public async Task SaveUsesSnapshotOfMutableArguments()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();
        var arguments = new List<string> { "--original" };

        var app = ConfigurationTestContext.CreateWin32App(
            ConfigurationTestContext.FirstAppId,
            "Snapshot App",
            arguments: arguments);
        var configuration = new DockConfiguration { Apps = [app], Entries = [] };

        var saveTask = store.SaveAsync(configuration, expectedRevision: 0);
        arguments.Add("--mutated-after-call");
        var saveResult = await saveTask;

        Assert.Equal(DockConfigurationSaveStatus.Saved, saveResult.Status);

        var loaded = await store.LoadAsync();
        Assert.Single(loaded.Configuration!.Apps[0].Launch.Arguments);
        Assert.Equal(
            "--original",
            loaded.Configuration.Apps[0].Launch.Arguments[0]);
    }

    [Fact]
    public async Task JsonFormatUsesStableCamelCaseStringIdsAndStringEnums()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();
        var configuration = ConfigurationTestContext.CreateTwoAppConfiguration();

        var saveResult = await store.SaveAsync(configuration, expectedRevision: 0);
        Assert.Equal(DockConfigurationSaveStatus.Saved, saveResult.Status);

        using var document = JsonDocument.Parse(context.ReadConfigurationFile());
        var root = document.RootElement;

        Assert.Equal(1, root.GetProperty("envelopeVersion").GetInt32());
        Assert.Equal(1L, root.GetProperty("revision").GetInt64());
        Assert.True(root.TryGetProperty("configuration", out var configurationElement));
        Assert.Equal(1, configurationElement.GetProperty("schemaVersion").GetInt32());

        var apps = configurationElement.GetProperty("apps").EnumerateArray().ToArray();
        var app = apps[0];

        Assert.Equal(ConfigurationTestContext.FirstAppId.Value.ToString("D"), app.GetProperty("id").GetString());
        Assert.Equal("Win32Application", app.GetProperty("kind").GetString());
        Assert.Equal("Executable", app.GetProperty("launch").GetProperty("kind").GetString());
        var arguments = app.GetProperty("launch").GetProperty("arguments").EnumerateArray().ToArray();
        Assert.Equal(3, arguments.Length);
        Assert.Equal("--profile", arguments[0].GetString());
        Assert.Equal(string.Empty, arguments[1].GetString());
        Assert.Equal(@"C:\Path With Space", arguments[2].GetString());
        Assert.Equal("File", app.GetProperty("icon").GetProperty("kind").GetString());
        Assert.Equal(@"C:\Icons\code.png", app.GetProperty("icon").GetProperty("reference").GetString());

        var entries = configurationElement.GetProperty("entries").EnumerateArray().ToArray();
        Assert.Equal(
            ConfigurationTestContext.SecondAppId.Value.ToString("D"),
            entries[0].GetProperty("appId").GetString());
        Assert.Equal(
            ConfigurationTestContext.FirstAppId.Value.ToString("D"),
            entries[1].GetProperty("appId").GetString());

        var rootPropertyNames = root.EnumerateObject().Select(property => property.Name).ToArray();
        Assert.Contains("envelopeVersion", rootPropertyNames);
        Assert.Contains("revision", rootPropertyNames);
        Assert.Contains("configuration", rootPropertyNames);

        var configurationPropertyNames = configurationElement.EnumerateObject()
            .Select(property => property.Name)
            .ToArray();
        Assert.Contains("schemaVersion", configurationPropertyNames);
        Assert.Contains("apps", configurationPropertyNames);
        Assert.Contains("entries", configurationPropertyNames);
        Assert.DoesNotContain("revision", configurationPropertyNames);

        var appPropertyNames = app.EnumerateObject().Select(property => property.Name).ToArray();
        Assert.Contains("isSystemPreset", appPropertyNames);
        Assert.DoesNotContain("isPinned", appPropertyNames);
        Assert.DoesNotContain("sortOrder", appPropertyNames);
        Assert.DoesNotContain("processId", appPropertyNames);
        Assert.DoesNotContain("hwnd", appPropertyNames);
        Assert.DoesNotContain("isRunning", appPropertyNames);
    }
}
