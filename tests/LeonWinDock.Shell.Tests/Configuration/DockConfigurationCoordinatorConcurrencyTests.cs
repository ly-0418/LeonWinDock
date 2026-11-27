using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;
using LeonWinDock.Shell.Configuration;
using Xunit;

namespace LeonWinDock.Shell.Tests.Configuration;

public sealed class DockConfigurationCoordinatorConcurrencyTests
{
    [Fact]
    public async Task ConcurrentSavesWithSameBaseRevisionRejectStaleSnapshot()
    {
        var store = new FakeDockConfigurationStore();
        await using var coordinator = await CreateInitializedAsync(
            store,
            TestConfigurationFactory.Empty(),
            1);

        var baseState = coordinator.State;
        var configurationA = TestConfigurationFactory.AddApp(
            baseState.Configuration!,
            TestConfigurationFactory.FirstAppId,
            "App A");
        var configurationB = TestConfigurationFactory.AddApp(
            baseState.Configuration!,
            TestConfigurationFactory.SecondAppId,
            "App B");

        store.SaveHandler = async (_, expectedRevision, cancellationToken) =>
        {
            await Task.Delay(40, cancellationToken).ConfigureAwait(false);
            return DockConfigurationSaveResult.Saved(expectedRevision + 1);
        };

        var first = coordinator.SaveAsync(configurationA, baseState.Revision);
        var second = coordinator.SaveAsync(configurationB, baseState.Revision);
        var results = await Task.WhenAll(first, second);

        var savedResults = results
            .Where(result => result.Status == ShellConfigurationSaveStatus.Saved)
            .ToArray();
        var conflictResults = results
            .Where(result => result.Status == ShellConfigurationSaveStatus.RevisionConflict)
            .ToArray();

        Assert.Single(savedResults);
        Assert.Single(conflictResults);
        Assert.Null(conflictResults[0].StoreStatus);
        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal([1L], store.ExpectedRevisions);
        Assert.Equal(2L, store.CurrentRevision);
        Assert.Equal(2L, coordinator.State.Revision);

        var finalConfiguration = Assert.IsType<DockConfiguration>(store.CurrentConfiguration);
        var finalApp = Assert.Single(finalConfiguration.Apps);
        Assert.Equal(
            savedResults[0].State.Configuration!.Apps[0].DisplayName,
            finalApp.DisplayName);
        Assert.Equal(
            savedResults[0].State.Configuration!.Apps[0].Id,
            finalApp.Id);
        Assert.Single(coordinator.State.Configuration!.Apps);
    }

    [Fact]
    public async Task ConflictedCallerCanRebaseAndSaveWithoutLosingPreviousChanges()
    {
        var store = new FakeDockConfigurationStore();
        await using var coordinator = await CreateInitializedAsync(
            store,
            TestConfigurationFactory.Empty(),
            1);

        var appA = TestConfigurationFactory.CreateApp(
            TestConfigurationFactory.FirstAppId,
            "App A");
        var initialA = new DockConfiguration
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion,
            Apps = [appA],
            Entries = [new DockEntry { AppId = TestConfigurationFactory.FirstAppId }],
        };

        var savedA = await coordinator.SaveAsync(initialA, 1);
        Assert.Equal(ShellConfigurationSaveStatus.Saved, savedA.Status);
        Assert.Equal(2L, savedA.Revision);

        var appB = TestConfigurationFactory.CreateApp(
            TestConfigurationFactory.SecondAppId,
            "App B");
        var staleB = new DockConfiguration
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion,
            Apps = [appB],
            Entries = [new DockEntry { AppId = TestConfigurationFactory.SecondAppId }],
        };

        var conflict = await coordinator.SaveAsync(staleB, 1);
        Assert.Equal(ShellConfigurationSaveStatus.RevisionConflict, conflict.Status);
        Assert.Null(conflict.StoreStatus);
        Assert.Equal(2L, conflict.Revision);
        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal([1L], store.ExpectedRevisions);
        Assert.Equal("App A", Assert.Single(coordinator.State.Configuration!.Apps).DisplayName);
        Assert.Equal(2L, store.CurrentRevision);

        var latest = coordinator.State;
        var rebased = new DockConfiguration
        {
            SchemaVersion = DockConfiguration.CurrentSchemaVersion,
            Apps = [.. latest.Configuration!.Apps, appB],
            Entries = [.. latest.Configuration.Entries, new DockEntry { AppId = appB.Id }],
        };

        var retry = await coordinator.SaveAsync(rebased, latest.Revision);

        Assert.Equal(ShellConfigurationSaveStatus.Saved, retry.Status);
        Assert.Equal(3L, retry.Revision);
        Assert.Equal([1L, 2L], store.ExpectedRevisions);
        Assert.Equal(2, store.SaveCallCount);
        Assert.Equal(3L, store.CurrentRevision);
        Assert.Equal(3L, coordinator.State.Revision);

        var finalConfiguration = Assert.IsType<DockConfiguration>(store.CurrentConfiguration);
        Assert.Equal(
            ["App A", "App B"],
            finalConfiguration.Apps.Select(app => app.DisplayName).ToArray());
        Assert.Equal(
            [TestConfigurationFactory.FirstAppId, TestConfigurationFactory.SecondAppId],
            finalConfiguration.Entries.Select(entry => entry.AppId).ToArray());
    }

    [Fact]
    public async Task StaleBaseRevisionDoesNotCallStoreSaveAsync()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        await using var coordinator = await CreateInitializedAsync(store, initial, 2);

        var rejected = TestConfigurationFactory.WithTwoApps();
        var result = await coordinator.SaveAsync(rejected, 1);

        Assert.Equal(ShellConfigurationSaveStatus.RevisionConflict, result.Status);
        Assert.Null(result.StoreStatus);
        Assert.Equal(2L, result.Revision);
        Assert.Equal(DockConfigurationLoadStatus.Loaded, result.ReloadStatus);
        Assert.Equal(2L, result.ReloadRevision);
        Assert.Equal(0, store.SaveCallCount);
        Assert.Empty(store.ExpectedRevisions);
        Assert.Equal(2L, store.CurrentRevision);
        Assert.Equal("Initial", Assert.Single(store.CurrentConfiguration!.Apps).DisplayName);
        Assert.Equal(2L, coordinator.State.Revision);
        Assert.Equal("Initial", Assert.Single(coordinator.State.Configuration!.Apps).DisplayName);
        Assert.Equal(2, store.LoadCallCount);
    }

    [Fact]
    public async Task ExternalStoreRevisionConflictReloadsLatestConfiguration()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        await using var coordinator = await CreateInitializedAsync(store, initial, 1);

        var external = TestConfigurationFactory.AddApp(
            TestConfigurationFactory.Empty(),
            TestConfigurationFactory.FirstAppId,
            "External App");
        store.SetDiskState(external, 2);

        var rejected = TestConfigurationFactory.AddApp(
            TestConfigurationFactory.Empty(),
            TestConfigurationFactory.SecondAppId,
            "Mine");
        var result = await coordinator.SaveAsync(rejected, 1);

        Assert.Equal(ShellConfigurationSaveStatus.RevisionConflict, result.Status);
        Assert.Equal(DockConfigurationSaveStatus.RevisionConflict, result.StoreStatus);
        Assert.Equal(2L, result.Revision);
        Assert.Equal(DockConfigurationLoadStatus.Loaded, result.ReloadStatus);
        Assert.Equal(2L, result.ReloadRevision);
        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal([1L], store.ExpectedRevisions);
        Assert.Equal(2L, store.CurrentRevision);
        Assert.Equal("External App", Assert.Single(store.CurrentConfiguration!.Apps).DisplayName);
        Assert.Equal(2L, coordinator.State.Revision);
        Assert.Equal("External App", Assert.Single(coordinator.State.Configuration!.Apps).DisplayName);
    }

    [Fact]
    public async Task MultipleConcurrentSavesWithSameBaseRevisionOnlyOneSucceeds()
    {
        var store = new FakeDockConfigurationStore();
        await using var coordinator = await CreateInitializedAsync(
            store,
            TestConfigurationFactory.Empty(),
            1);

        store.SaveHandler = async (_, expectedRevision, cancellationToken) =>
        {
            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            return DockConfigurationSaveResult.Saved(expectedRevision + 1);
        };

        var baseState = coordinator.State;
        var configurations = Enumerable.Range(0, 4)
            .Select(index => TestConfigurationFactory.AddApp(
                baseState.Configuration!,
                TestConfigurationFactory.FirstAppId,
                $"App {index}"))
            .ToArray();
        var saves = configurations
            .Select(configuration => coordinator.SaveAsync(configuration, baseState.Revision))
            .ToArray();
        var results = await Task.WhenAll(saves);

        var savedResults = results
            .Where(result => result.Status == ShellConfigurationSaveStatus.Saved)
            .ToArray();
        var conflictResults = results
            .Where(result => result.Status == ShellConfigurationSaveStatus.RevisionConflict)
            .ToArray();

        Assert.Single(savedResults);
        Assert.Equal(3, conflictResults.Length);
        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal([1L], store.ExpectedRevisions);
        Assert.Equal(1, store.MaxConcurrentSaves);
        Assert.Equal(2L, store.CurrentRevision);
        Assert.Equal(2L, coordinator.State.Revision);

        var finalConfiguration = Assert.IsType<DockConfiguration>(store.CurrentConfiguration);
        Assert.Single(finalConfiguration.Apps);
        Assert.Single(coordinator.State.Configuration!.Apps);
        Assert.Equal(
            savedResults[0].State.Configuration!.Apps[0].DisplayName,
            finalConfiguration.Apps[0].DisplayName);
    }

    [Fact]
    public async Task SequentialSavesBasedOnLatestRevisionPreserveBothApplications()
    {
        var store = new FakeDockConfigurationStore();
        await using var coordinator = await CreateInitializedAsync(
            store,
            TestConfigurationFactory.Empty(),
            1);

        var configurationA = TestConfigurationFactory.AddApp(
            TestConfigurationFactory.Empty(),
            TestConfigurationFactory.FirstAppId,
            "App A");
        var savedA = await coordinator.SaveAsync(configurationA, 1);
        Assert.Equal(ShellConfigurationSaveStatus.Saved, savedA.Status);

        var stateAfterA = coordinator.State;
        var configurationB = TestConfigurationFactory.AddApp(
            stateAfterA.Configuration!,
            TestConfigurationFactory.SecondAppId,
            "App B");
        var savedB = await coordinator.SaveAsync(configurationB, stateAfterA.Revision);

        Assert.Equal(ShellConfigurationSaveStatus.Saved, savedB.Status);
        Assert.Equal([1L, 2L], store.ExpectedRevisions);
        Assert.Equal(2, store.SaveCallCount);
        Assert.Equal(1, store.MaxConcurrentSaves);
        Assert.Equal(3L, coordinator.State.Revision);
        Assert.Equal(
            ["App A", "App B"],
            Assert.IsType<DockConfiguration>(store.CurrentConfiguration)
                .Apps.Select(app => app.DisplayName).ToArray());
    }

    [Fact]
    public async Task ReloadDuringSaveIsSerializedAndLeavesLatestDiskState()
    {
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(
            TestConfigurationFactory.WithOneApp("Initial"),
            1));
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(
            TestConfigurationFactory.WithTwoApps(),
            9));

        await using var coordinator = new DockConfigurationCoordinator(store);
        await coordinator.InitializeAsync();

        var saveStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSave = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        store.SaveHandler = async (_, expectedRevision, _) =>
        {
            saveStarted.TrySetResult(true);
            await releaseSave.Task.ConfigureAwait(false);
            return DockConfigurationSaveResult.Saved(expectedRevision + 1);
        };

        var saveTask = coordinator.SaveAsync(
            TestConfigurationFactory.WithOneApp("Saved"),
            1);
        await saveStarted.Task;
        var reloadTask = coordinator.ReloadAsync();
        releaseSave.TrySetResult(true);

        var saveResult = await saveTask;
        var reloadResult = await reloadTask;

        Assert.Equal(ShellConfigurationSaveStatus.Saved, saveResult.Status);
        Assert.Equal(2L, saveResult.Revision);
        Assert.Equal(DockConfigurationLoadStatus.Loaded, reloadResult.Status);
        Assert.Equal(9L, reloadResult.Revision);
        Assert.Equal(2, store.LoadCallCount);
        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal(9L, coordinator.State.Revision);
        Assert.Equal(2, coordinator.State.Configuration!.Apps.Count);
    }

    [Fact]
    public async Task DisposeWhileSavePendingCancelsSaveAndWaitsForGate()
    {
        var store = new FakeDockConfigurationStore();
        await using var coordinator = await CreateInitializedAsync(
            store,
            TestConfigurationFactory.WithOneApp("Initial"),
            1);

        store.SaveHandler = async (_, _, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            return DockConfigurationSaveResult.Saved(2);
        };

        var saveTask = coordinator.SaveAsync(TestConfigurationFactory.WithTwoApps(), 1);
        await store.SaveStarted.Task;

        var disposeTask = coordinator.DisposeAsync().AsTask();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saveTask);
        await disposeTask;

        Assert.Equal(1L, coordinator.State.Revision);
        Assert.Equal("Initial", Assert.Single(coordinator.State.Configuration!.Apps).DisplayName);
    }

    private static async Task<DockConfigurationCoordinator> CreateInitializedAsync(
        FakeDockConfigurationStore store,
        DockConfiguration configuration,
        long revision)
    {
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(configuration, revision));
        var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();
        Assert.True(state.IsInitialized);
        Assert.Equal(revision, state.Revision);
        return coordinator;
    }
}
