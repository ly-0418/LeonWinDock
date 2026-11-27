using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;
using LeonWinDock.Shell.Configuration;
using Xunit;

namespace LeonWinDock.Shell.Tests.Configuration;

public sealed class DockConfigurationCoordinatorInitializationTests
{
    [Fact]
    public async Task LoadedIsAcceptedWithoutSaving()
    {
        var configuration = TestConfigurationFactory.WithOneApp("Loaded App");
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(configuration, 4));

        await using var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();

        Assert.Equal(ShellConfigurationStatus.Loaded, state.Status);
        Assert.Equal(4, state.Revision);
        Assert.Equal(DockConfigurationLoadStatus.Loaded, state.LastLoadStatus);
        Assert.Null(state.LastSaveStatus);
        Assert.True(state.IsInitialized);
        Assert.False(state.IsRecoveredFromBackup);
        Assert.False(state.HasRevisionConflict);
        Assert.Null(state.Error);
        Assert.Equal("Loaded App", Assert.Single(state.Configuration!.Apps).DisplayName);
        Assert.Equal(0, store.SaveCallCount);
        Assert.Equal(1, store.LoadCallCount);
    }

    [Fact]
    public async Task NotFoundCreatesValidEmptyConfigurationAndSavesWithRevisionZero()
    {
        var store = new FakeDockConfigurationStore();

        await using var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();

        Assert.Equal(ShellConfigurationStatus.DefaultCreated, state.Status);
        Assert.Equal(1, state.Revision);
        Assert.Equal(DockConfigurationLoadStatus.NotFound, state.LastLoadStatus);
        Assert.Equal(DockConfigurationSaveStatus.Saved, state.LastSaveStatus);
        Assert.True(state.IsInitialized);
        Assert.False(state.IsRecoveredFromBackup);
        Assert.Empty(state.Configuration!.Apps);
        Assert.Empty(state.Configuration.Entries);
        Assert.Equal(DockConfiguration.CurrentSchemaVersion, state.Configuration.SchemaVersion);
        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal([0L], store.ExpectedRevisions);

        var saved = Assert.Single(store.SavedConfigurations);
        Assert.NotNull(saved);
        Assert.Empty(saved.Apps);
        Assert.Empty(saved.Entries);
        Assert.Equal(DockConfiguration.CurrentSchemaVersion, saved.SchemaVersion);
    }

    [Fact]
    public async Task NotFoundInitialSaveRevisionConflictReloadsLatestInsteadOfRetryingZero()
    {
        var latest = TestConfigurationFactory.WithTwoApps();
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.NotFound());
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(latest, 7));
        store.EnqueueSave(DockConfigurationSaveResult.RevisionConflict(7));

        await using var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();

        Assert.Equal(ShellConfigurationStatus.Loaded, state.Status);
        Assert.Equal(7L, state.Revision);
        Assert.Equal(DockConfigurationLoadStatus.Loaded, state.LastLoadStatus);
        Assert.Equal(DockConfigurationSaveStatus.RevisionConflict, state.LastSaveStatus);
        Assert.True(state.IsInitialized);
        Assert.True(state.HasRevisionConflict);
        Assert.Equal(2, store.LoadCallCount);
        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal([0L], store.ExpectedRevisions);
        Assert.Equal(2, state.Configuration!.Apps.Count);
    }

    [Fact]
    public async Task NotFoundInitialSaveRevisionConflictReloadNotFoundRemainsFailed()
    {
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.NotFound());
        store.EnqueueLoad(DockConfigurationLoadResult.NotFound());
        store.EnqueueSave(DockConfigurationSaveResult.RevisionConflict(3));

        await using var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();

        Assert.Equal(ShellConfigurationStatus.Failed, state.Status);
        Assert.False(state.IsInitialized);
        Assert.Null(state.Configuration);
        Assert.Equal(0, state.Revision);
        Assert.Equal(DockConfigurationLoadStatus.NotFound, state.LastLoadStatus);
        Assert.Equal(DockConfigurationSaveStatus.RevisionConflict, state.LastSaveStatus);
        Assert.True(state.HasRevisionConflict);
        Assert.Equal(
            ShellConfigurationErrorCodes.InitialSaveConflictReloadNotFound,
            state.Error!.Code);
        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal([0L], store.ExpectedRevisions);
    }

    [Fact]
    public async Task NotFoundInitialSaveValidationFailedIsNotReportedAsInitialized()
    {
        var validationError = new DockConfigurationValidationError(
            "TEST_INVALID",
            "apps",
            "测试验证失败。");
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.NotFound());
        store.EnqueueSave(DockConfigurationSaveResult.ValidationFailed([validationError]));

        await using var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();

        Assert.Equal(ShellConfigurationStatus.Failed, state.Status);
        Assert.False(state.IsInitialized);
        Assert.Null(state.Configuration);
        Assert.Equal(DockConfigurationLoadStatus.NotFound, state.LastLoadStatus);
        Assert.Equal(DockConfigurationSaveStatus.ValidationFailed, state.LastSaveStatus);
        Assert.Equal(ShellConfigurationErrorCodes.InitialSaveValidationFailed, state.Error!.Code);
        Assert.Contains(state.ValidationErrors, error => error.Code == "TEST_INVALID");
    }

    [Fact]
    public async Task NotFoundInitialSaveFailedIsNotReportedAsInitialized()
    {
        var storeError = new DockConfigurationStoreError(
            DockConfigurationStoreErrorCodes.IoError,
            "首次保存 IO 失败。");
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.NotFound());
        store.EnqueueSave(DockConfigurationSaveResult.Failed(storeError));

        await using var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();

        Assert.Equal(ShellConfigurationStatus.Failed, state.Status);
        Assert.False(state.IsInitialized);
        Assert.Null(state.Configuration);
        Assert.Equal(0, state.Revision);
        Assert.Equal(DockConfigurationLoadStatus.NotFound, state.LastLoadStatus);
        Assert.Equal(DockConfigurationSaveStatus.Failed, state.LastSaveStatus);
        Assert.Equal(DockConfigurationStoreErrorCodes.IoError, state.Error!.Code);
    }

    [Fact]
    public async Task RecoveredFromBackupIsAcceptedWithoutCreatingEmptyConfiguration()
    {
        var recovered = TestConfigurationFactory.WithOneApp("Recovered App");
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.RecoveredFromBackup(recovered, 5));

        await using var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();

        Assert.Equal(ShellConfigurationStatus.RecoveredFromBackup, state.Status);
        Assert.Equal(5, state.Revision);
        Assert.Equal(DockConfigurationLoadStatus.RecoveredFromBackup, state.LastLoadStatus);
        Assert.True(state.IsInitialized);
        Assert.True(state.IsRecoveredFromBackup);
        Assert.Equal("Recovered App", Assert.Single(state.Configuration!.Apps).DisplayName);
        Assert.Equal(0, store.SaveCallCount);
    }

    [Fact]
    public async Task InvalidDoesNotCreateEmptyConfigurationOrOverwrite()
    {
        var validationError = new DockConfigurationValidationError(
            "INVALID_DATA",
            "apps",
            "配置损坏。");
        var storeError = new DockConfigurationStoreError(
            DockConfigurationStoreErrorCodes.InvalidData,
            "配置数据无效。");
        var loadResult = DockConfigurationLoadResult.Invalid([validationError], storeError);
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(loadResult);

        await using var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();

        Assert.Equal(ShellConfigurationStatus.Invalid, state.Status);
        Assert.False(state.IsInitialized);
        Assert.Null(state.Configuration);
        Assert.Equal(0, state.Revision);
        Assert.Equal(DockConfigurationLoadStatus.Invalid, state.LastLoadStatus);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidData, state.Error!.Code);
        Assert.Contains(state.ValidationErrors, error => error.Code == "INVALID_DATA");
        Assert.Equal(0, store.SaveCallCount);
    }

    [Theory]
    [InlineData(DockConfigurationLoadStatus.UnsupportedSchemaVersion)]
    [InlineData(DockConfigurationLoadStatus.UnsupportedEnvelopeVersion)]
    [InlineData(DockConfigurationLoadStatus.Failed)]
    public async Task OtherLoadFailuresAreReportedWithoutCreatingOrOverwriting(
        DockConfigurationLoadStatus loadStatus)
    {
        var storeError = new DockConfigurationStoreError(
            "TEST_LOAD_FAILURE",
            $"测试加载失败：{loadStatus}。");
        var loadResult = loadStatus switch
        {
            DockConfigurationLoadStatus.UnsupportedSchemaVersion =>
                DockConfigurationLoadResult.UnsupportedSchemaVersion(storeError),
            DockConfigurationLoadStatus.UnsupportedEnvelopeVersion =>
                DockConfigurationLoadResult.UnsupportedEnvelopeVersion(storeError),
            DockConfigurationLoadStatus.Failed =>
                DockConfigurationLoadResult.Failed(storeError),
            _ => throw new ArgumentOutOfRangeException(nameof(loadStatus)),
        };

        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(loadResult);

        await using var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();

        var expectedShellStatus = loadStatus switch
        {
            DockConfigurationLoadStatus.UnsupportedSchemaVersion =>
                ShellConfigurationStatus.UnsupportedSchemaVersion,
            DockConfigurationLoadStatus.UnsupportedEnvelopeVersion =>
                ShellConfigurationStatus.UnsupportedEnvelopeVersion,
            _ => ShellConfigurationStatus.Failed,
        };

        Assert.Equal(expectedShellStatus, state.Status);
        Assert.False(state.IsInitialized);
        Assert.Null(state.Configuration);
        Assert.Equal(0, state.Revision);
        Assert.Equal(loadStatus, state.LastLoadStatus);
        Assert.Equal("TEST_LOAD_FAILURE", state.Error!.Code);
        Assert.Equal(0, store.SaveCallCount);
    }

    [Fact]
    public async Task LoadCancellationPropagatesOperationCanceledException()
    {
        var store = new FakeDockConfigurationStore();
        var loadStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        store.LoadHandler = async cancellationToken =>
        {
            loadStarted.TrySetResult(true);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            return DockConfigurationLoadResult.NotFound();
        };

        await using var coordinator = new DockConfigurationCoordinator(store);
        using var cancellation = new CancellationTokenSource();

        var initializeTask = coordinator.InitializeAsync(cancellation.Token);
        await loadStarted.Task;
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => initializeTask);
        Assert.Equal(ShellConfigurationStatus.NotInitialized, coordinator.State.Status);
        Assert.False(coordinator.IsInitialized);
        Assert.Equal(0, store.SaveCallCount);
    }
}
