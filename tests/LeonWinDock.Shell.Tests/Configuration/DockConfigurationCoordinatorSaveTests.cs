using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;
using LeonWinDock.Shell.Configuration;
using Xunit;

namespace LeonWinDock.Shell.Tests.Configuration;

public sealed class DockConfigurationCoordinatorSaveTests
{
    [Fact]
    public async Task SaveNormalSuccessUpdatesConfigurationAndRevision()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        var updated = TestConfigurationFactory.WithTwoApps();
        await using var coordinator = await CreateInitializedAsync(store, initial, 2);

        var result = await coordinator.SaveAsync(updated, 2);

        Assert.Equal(ShellConfigurationSaveStatus.Saved, result.Status);
        Assert.Equal(3L, result.Revision);
        Assert.Equal(DockConfigurationSaveStatus.Saved, result.StoreStatus);
        Assert.Null(result.Error);
        Assert.Empty(result.ValidationErrors);
        Assert.Equal([2L], store.ExpectedRevisions);
        Assert.Equal(1, store.SaveCallCount);

        var state = coordinator.State;
        Assert.Equal(3L, state.Revision);
        Assert.Equal(DockConfigurationSaveStatus.Saved, state.LastSaveStatus);
        Assert.False(state.HasRevisionConflict);
        Assert.Equal(2, state.Configuration!.Apps.Count);
        Assert.Equal("First", state.Configuration.Apps[0].DisplayName);
        Assert.Equal(result.Revision, state.Revision);
    }

    [Fact]
    public async Task SaveRevisionConflictReloadsLatestAndNeverReusesOldRevision()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        var latest = TestConfigurationFactory.WithTwoApps();
        await using var coordinator = await CreateInitializedAsync(store, initial, 2);

        store.EnqueueSave(DockConfigurationSaveResult.RevisionConflict(9));
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(latest, 9));

        var conflict = await coordinator.SaveAsync(
            TestConfigurationFactory.WithOneApp("Mine"),
            2);

        Assert.Equal(ShellConfigurationSaveStatus.RevisionConflict, conflict.Status);
        Assert.Equal(9L, conflict.Revision);
        Assert.Equal(DockConfigurationSaveStatus.RevisionConflict, conflict.StoreStatus);
        Assert.Equal(DockConfigurationStoreErrorCodes.RevisionConflict, conflict.Error!.Code);
        Assert.Equal(DockConfigurationLoadStatus.Loaded, conflict.ReloadStatus);
        Assert.Equal(9L, conflict.ReloadRevision);
        Assert.Null(conflict.ReloadError);
        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal(2, store.LoadCallCount);
        Assert.Equal([2L], store.ExpectedRevisions);

        var conflictedState = coordinator.State;
        Assert.True(conflictedState.HasRevisionConflict);
        Assert.Equal(9L, conflictedState.Revision);
        Assert.Equal(DockConfigurationSaveStatus.RevisionConflict, conflictedState.LastSaveStatus);
        Assert.Equal(2, conflictedState.Configuration!.Apps.Count);

        var next = await coordinator.SaveAsync(
            TestConfigurationFactory.WithTwoApps(),
            9);
        Assert.Equal(ShellConfigurationSaveStatus.Saved, next.Status);
        Assert.Equal(10L, next.Revision);
        Assert.Equal([2L, 9L], store.ExpectedRevisions);
        Assert.False(coordinator.State.HasRevisionConflict);
    }

    [Fact]
    public async Task SaveRevisionConflictReloadInvalidLeavesConflictAndInvalidState()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        await using var coordinator = await CreateInitializedAsync(store, initial, 2);

        var loadError = new DockConfigurationStoreError(
            DockConfigurationStoreErrorCodes.InvalidData,
            "冲突后读到无效配置。");
        var validationError = new DockConfigurationValidationError(
            "INVALID_DATA",
            "apps",
            "冲突后配置无效。");
        store.EnqueueSave(DockConfigurationSaveResult.RevisionConflict(5));
        store.EnqueueLoad(DockConfigurationLoadResult.Invalid([validationError], loadError));

        var result = await coordinator.SaveAsync(TestConfigurationFactory.WithTwoApps(), 2);

        Assert.Equal(ShellConfigurationSaveStatus.RevisionConflict, result.Status);
        Assert.Equal(DockConfigurationLoadStatus.Invalid, result.ReloadStatus);
        Assert.Equal(0L, result.ReloadRevision);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidData, result.ReloadError!.Code);

        var state = coordinator.State;
        Assert.Equal(ShellConfigurationStatus.Invalid, state.Status);
        Assert.False(state.IsInitialized);
        Assert.True(state.HasRevisionConflict);
        Assert.Equal(DockConfigurationLoadStatus.Invalid, state.LastLoadStatus);
        Assert.Equal(DockConfigurationSaveStatus.RevisionConflict, state.LastSaveStatus);
        Assert.Null(state.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidData, state.Error!.Code);
    }

    [Fact]
    public async Task SaveStoreValidationFailedDoesNotUpdateRevision()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        await using var coordinator = await CreateInitializedAsync(store, initial, 2);

        var validationError = new DockConfigurationValidationError(
            "STORE_VALIDATION",
            "apps",
            "Store 验证失败。");
        store.EnqueueSave(DockConfigurationSaveResult.ValidationFailed([validationError]));

        var result = await coordinator.SaveAsync(TestConfigurationFactory.WithTwoApps(), 2);

        Assert.Equal(ShellConfigurationSaveStatus.ValidationFailed, result.Status);
        Assert.Equal(2L, result.Revision);
        Assert.Single(result.ValidationErrors);
        Assert.Equal("STORE_VALIDATION", result.ValidationErrors[0].Code);

        var state = coordinator.State;
        Assert.Equal(2L, state.Revision);
        Assert.Equal(DockConfigurationSaveStatus.ValidationFailed, state.LastSaveStatus);
        Assert.Equal("Initial", Assert.Single(state.Configuration!.Apps).DisplayName);
    }

    [Fact]
    public async Task SaveLocalValidationFailedDoesNotCallStore()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        await using var coordinator = await CreateInitializedAsync(store, initial, 2);

        var result = await coordinator.SaveAsync(
            TestConfigurationFactory.WithInvalidAppId(),
            2);

        Assert.Equal(ShellConfigurationSaveStatus.ValidationFailed, result.Status);
        Assert.Equal(0, store.SaveCallCount);
        Assert.Equal(2L, coordinator.State.Revision);
        Assert.False(coordinator.State.HasRevisionConflict);
        Assert.NotEmpty(result.ValidationErrors);
        Assert.Contains(result.ValidationErrors, error => error.Code == "APP_ID_EMPTY");
    }

    [Fact]
    public async Task SaveStoreFailedPreservesRevisionAndError()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        await using var coordinator = await CreateInitializedAsync(store, initial, 2);

        var storeError = new DockConfigurationStoreError(
            DockConfigurationStoreErrorCodes.IoError,
            "保存 IO 失败。");
        store.EnqueueSave(DockConfigurationSaveResult.Failed(storeError));

        var result = await coordinator.SaveAsync(TestConfigurationFactory.WithTwoApps(), 2);

        Assert.Equal(ShellConfigurationSaveStatus.Failed, result.Status);
        Assert.Equal(2L, result.Revision);
        Assert.Equal(DockConfigurationStoreErrorCodes.IoError, result.Error!.Code);
        Assert.Equal(2L, coordinator.State.Revision);
        Assert.Equal(DockConfigurationSaveStatus.Failed, coordinator.State.LastSaveStatus);
        Assert.Equal("Initial", Assert.Single(coordinator.State.Configuration!.Apps).DisplayName);
    }

    [Theory]
    [InlineData(DockConfigurationSaveStatus.UnsupportedSchemaVersion)]
    [InlineData(DockConfigurationSaveStatus.UnsupportedEnvelopeVersion)]
    public async Task SaveUnsupportedStoreVersionsDoNotUpdateRevision(
        DockConfigurationSaveStatus storeStatus)
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        await using var coordinator = await CreateInitializedAsync(store, initial, 2);

        var storeError = new DockConfigurationStoreError("TEST_UNSUPPORTED", "测试不支持版本。");
        var saveResult = storeStatus switch
        {
            DockConfigurationSaveStatus.UnsupportedSchemaVersion =>
                DockConfigurationSaveResult.UnsupportedSchemaVersion(storeError),
            DockConfigurationSaveStatus.UnsupportedEnvelopeVersion =>
                DockConfigurationSaveResult.UnsupportedEnvelopeVersion(storeError),
            _ => throw new ArgumentOutOfRangeException(nameof(storeStatus)),
        };
        store.EnqueueSave(saveResult);

        var result = await coordinator.SaveAsync(TestConfigurationFactory.WithTwoApps(), 2);

        var expectedStatus = storeStatus switch
        {
            DockConfigurationSaveStatus.UnsupportedSchemaVersion =>
                ShellConfigurationSaveStatus.UnsupportedSchemaVersion,
            DockConfigurationSaveStatus.UnsupportedEnvelopeVersion =>
                ShellConfigurationSaveStatus.UnsupportedEnvelopeVersion,
            _ => throw new ArgumentOutOfRangeException(nameof(storeStatus)),
        };
        Assert.Equal(expectedStatus, result.Status);
        Assert.Equal(storeStatus, result.StoreStatus);
        Assert.Equal(2L, result.Revision);
        Assert.Equal("TEST_UNSUPPORTED", result.Error!.Code);
        Assert.Equal(2L, coordinator.State.Revision);
        Assert.Equal(storeStatus, coordinator.State.LastSaveStatus);
    }

    [Fact]
    public async Task SaveNotInitializedIsRejectedWithoutCallingStore()
    {
        var store = new FakeDockConfigurationStore();
        await using var coordinator = new DockConfigurationCoordinator(store);

        var result = await coordinator.SaveAsync(TestConfigurationFactory.Empty(), 0);

        Assert.Equal(ShellConfigurationSaveStatus.NotInitialized, result.Status);
        Assert.Null(result.StoreStatus);
        Assert.Equal(ShellConfigurationErrorCodes.NotInitialized, result.Error!.Code);
        Assert.False(result.IsSuccess);
        Assert.Equal(0, store.SaveCallCount);
        Assert.Equal(ShellConfigurationStatus.NotInitialized, coordinator.State.Status);
    }

    [Fact]
    public async Task SaveNotInitializedWithInvalidConfigurationStillReportsNotInitialized()
    {
        var store = new FakeDockConfigurationStore();
        await using var coordinator = new DockConfigurationCoordinator(store);

        var result = await coordinator.SaveAsync(
            TestConfigurationFactory.WithInvalidAppId(),
            0);

        Assert.Equal(ShellConfigurationSaveStatus.NotInitialized, result.Status);
        Assert.Equal(0, store.SaveCallCount);
        Assert.False(coordinator.State.IsInitialized);
    }

    [Fact]
    public async Task SaveCancellationPropagatesAndLeavesStateUnchanged()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        await using var coordinator = await CreateInitializedAsync(store, initial, 2);

        store.SaveHandler = async (_, _, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            return DockConfigurationSaveResult.Saved(3);
        };

        using var cancellation = new CancellationTokenSource();
        var saveTask = coordinator.SaveAsync(
            TestConfigurationFactory.WithTwoApps(),
            2,
            cancellation.Token);
        await store.SaveStarted.Task;
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => saveTask);
        Assert.Equal(2L, coordinator.State.Revision);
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
