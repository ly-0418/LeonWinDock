using LeonWinDock.Core.Configuration;
using LeonWinDock.Platform.Windows.Configuration;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Configuration;

public sealed class DockConfigurationStoreRevisionTests
{
    [Fact]
    public async Task SecondSaveIncrementsRevision()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var first = await store.SaveAsync(
            ConfigurationTestContext.CreateEmptyConfiguration(),
            expectedRevision: 0);
        var second = await store.SaveAsync(
            ConfigurationTestContext.CreateOrphanAppConfiguration(),
            expectedRevision: 1);

        Assert.Equal(DockConfigurationSaveStatus.Saved, first.Status);
        Assert.Equal(1L, first.Revision);
        Assert.Equal(DockConfigurationSaveStatus.Saved, second.Status);
        Assert.Equal(2L, second.Revision);

        var loaded = await store.LoadAsync();
        Assert.Equal(DockConfigurationLoadStatus.Loaded, loaded.Status);
        Assert.Equal(2L, loaded.Revision);
    }

    [Fact]
    public async Task OldRevisionConflictReturnsCurrentRevisionAndDoesNotChangeFile()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();
        var first = await store.SaveAsync(
            ConfigurationTestContext.CreateEmptyConfiguration(),
            expectedRevision: 0);
        Assert.Equal(1L, first.Revision);

        var originalText = context.ReadConfigurationFile();
        var result = await store.SaveAsync(
            ConfigurationTestContext.CreateOrphanAppConfiguration(),
            expectedRevision: 0);

        Assert.Equal(DockConfigurationSaveStatus.RevisionConflict, result.Status);
        Assert.Equal(1L, result.Revision);
        Assert.Equal(DockConfigurationStoreErrorCodes.RevisionConflict, result.Error!.Code);
        Assert.Equal(originalText, context.ReadConfigurationFile());

        var loaded = await store.LoadAsync();
        Assert.Equal(1L, loaded.Revision);
        Assert.Empty(loaded.Configuration!.Apps);
    }

    [Fact]
    public async Task ExternalRevisionChangeIsObservedBeforeSave()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();
        var first = await store.SaveAsync(
            ConfigurationTestContext.CreateEmptyConfiguration(),
            expectedRevision: 0);
        Assert.Equal(1L, first.Revision);

        context.WriteConfigurationEnvelope(5);
        var externallyChangedText = context.ReadConfigurationFile();

        var result = await store.SaveAsync(
            ConfigurationTestContext.CreateOrphanAppConfiguration(),
            expectedRevision: 1);

        Assert.Equal(DockConfigurationSaveStatus.RevisionConflict, result.Status);
        Assert.Equal(5L, result.Revision);
        Assert.Equal(externallyChangedText, context.ReadConfigurationFile());
    }

    [Fact]
    public async Task ValidationFailureDoesNotChangeRevision()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();
        var first = await store.SaveAsync(
            ConfigurationTestContext.CreateEmptyConfiguration(),
            expectedRevision: 0);
        Assert.Equal(1L, first.Revision);

        var originalText = context.ReadConfigurationFile();
        var app = ConfigurationTestContext.CreateWin32App(
            new LeonWinDock.Core.Apps.AppItemId(Guid.Empty),
            "Bad Id");
        var invalid = new LeonWinDock.Core.Apps.DockConfiguration { Apps = [app], Entries = [] };

        var result = await store.SaveAsync(invalid, expectedRevision: 1);

        Assert.Equal(DockConfigurationSaveStatus.ValidationFailed, result.Status);
        Assert.Equal(originalText, context.ReadConfigurationFile());
        Assert.Equal(1L, (await store.LoadAsync()).Revision);
    }

    [Fact]
    public async Task NegativeExpectedRevisionFailsWithoutWriting()
    {
        using var context = new ConfigurationTestContext();
        var result = await context.CreateStore().SaveAsync(
            ConfigurationTestContext.CreateEmptyConfiguration(),
            expectedRevision: -1);

        Assert.Equal(DockConfigurationSaveStatus.Failed, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.RevisionInvalid, result.Error!.Code);
        Assert.False(File.Exists(context.ConfigurationPath));
        Assert.Empty(context.GetTemporaryFiles());
    }

    [Fact]
    public async Task RevisionMaxValueCannotBeIncremented()
    {
        using var context = new ConfigurationTestContext();
        context.WriteConfigurationEnvelope(long.MaxValue);
        var originalText = context.ReadConfigurationFile();

        var result = await context.CreateStore().SaveAsync(
            ConfigurationTestContext.CreateEmptyConfiguration(),
            expectedRevision: long.MaxValue);

        Assert.Equal(DockConfigurationSaveStatus.Failed, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.RevisionOverflow, result.Error!.Code);
        Assert.Equal(originalText, context.ReadConfigurationFile());
    }

    [Fact]
    public async Task ConcurrentSavesOnSameStoreOnlyOneSucceeds()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var firstTask = store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        var secondTask = store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 0);
        var results = await Task.WhenAll(firstTask, secondTask);

        var saved = results.Single(result => result.Status == DockConfigurationSaveStatus.Saved);
        var conflict = results.Single(result => result.Status == DockConfigurationSaveStatus.RevisionConflict);
        Assert.Equal(1L, saved.Revision);
        Assert.Equal(1L, conflict.Revision);

        var loaded = await store.LoadAsync();
        Assert.Equal(DockConfigurationLoadStatus.Loaded, loaded.Status);
        Assert.Equal(1L, loaded.Revision);
        Assert.NotNull(loaded.Configuration);
    }

    [Fact]
    public async Task ConcurrentSavesOnTwoStoreInstancesOnlyOneSucceeds()
    {
        using var context = new ConfigurationTestContext();
        var firstStore = context.CreateStore();
        var secondStore = context.CreateStore();

        var firstTask = firstStore.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        var secondTask = secondStore.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 0);
        var results = await Task.WhenAll(firstTask, secondTask);

        Assert.Equal(
            1,
            results.Count(result => result.Status == DockConfigurationSaveStatus.Saved));
        Assert.Equal(
            1,
            results.Count(result => result.Status == DockConfigurationSaveStatus.RevisionConflict));

        var loaded = await firstStore.LoadAsync();
        Assert.Equal(1L, loaded.Revision);
    }

    [Fact]
    public async Task ConcurrentLoadAndSaveNeverObservePartialConfiguration()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var saveTask = store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        var loadTask = store.LoadAsync();
        await Task.WhenAll(saveTask, loadTask);

        var saveResult = await saveTask;
        var loadResult = await loadTask;

        Assert.Equal(DockConfigurationSaveStatus.Saved, saveResult.Status);
        Assert.True(
            loadResult.Status is DockConfigurationLoadStatus.NotFound or DockConfigurationLoadStatus.Loaded);
        if (loadResult.Status == DockConfigurationLoadStatus.Loaded)
        {
            Assert.Equal(1L, loadResult.Revision);
            Assert.NotNull(loadResult.Configuration);
        }
        Assert.DoesNotContain(
            loadResult.Status,
            new[]
            {
                DockConfigurationLoadStatus.Invalid,
                DockConfigurationLoadStatus.Failed,
                DockConfigurationLoadStatus.UnsupportedSchemaVersion,
                DockConfigurationLoadStatus.UnsupportedEnvelopeVersion,
            });
    }
}
