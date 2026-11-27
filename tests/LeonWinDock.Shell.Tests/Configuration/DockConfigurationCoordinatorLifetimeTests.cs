using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;
using LeonWinDock.Shell.Configuration;
using Xunit;

namespace LeonWinDock.Shell.Tests.Configuration;

public sealed class DockConfigurationCoordinatorLifetimeTests
{
    [Fact]
    public async Task LoadedInitializationThenDisposeDoesNotAutoSave()
    {
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(
            TestConfigurationFactory.WithOneApp("Loaded"),
            3));

        var coordinator = new DockConfigurationCoordinator(store);
        var state = await coordinator.InitializeAsync();
        Assert.True(state.IsInitialized);

        await coordinator.DisposeAsync();

        Assert.Equal(0, store.SaveCallCount);
        Assert.Equal(3L, coordinator.State.Revision);
        Assert.Equal(ShellConfigurationStatus.Loaded, coordinator.State.Status);
    }

    [Fact]
    public async Task DisposeWithoutInitializeIsSafeAndRejectsNewOperations()
    {
        var store = new FakeDockConfigurationStore();
        var coordinator = new DockConfigurationCoordinator(store);

        await coordinator.DisposeAsync();

        Assert.Equal(ShellConfigurationStatus.NotInitialized, coordinator.State.Status);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => coordinator.InitializeAsync());
        await Assert.ThrowsAsync<ObjectDisposedException>(() => coordinator.ReloadAsync());
        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => coordinator.SaveAsync(TestConfigurationFactory.Empty(), 0));
        Assert.Equal(0, store.LoadCallCount);
        Assert.Equal(0, store.SaveCallCount);
    }

    [Fact]
    public async Task DoubleDisposeDoesNotThrow()
    {
        var coordinator = new DockConfigurationCoordinator(new FakeDockConfigurationStore());

        await coordinator.DisposeAsync();
        await coordinator.DisposeAsync();
    }

    [Fact]
    public async Task DisposeWhileInitializationPendingCancelsLoadAndWaits()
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

        var coordinator = new DockConfigurationCoordinator(store);
        var initializeTask = coordinator.InitializeAsync();
        await loadStarted.Task;

        var disposeTask = coordinator.DisposeAsync().AsTask();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => initializeTask);
        await disposeTask;

        Assert.Equal(ShellConfigurationStatus.NotInitialized, coordinator.State.Status);
        Assert.False(coordinator.IsInitialized);
    }

    [Fact]
    public async Task PreCanceledTokenPropagatesBeforeStoreIsCalled()
    {
        var store = new FakeDockConfigurationStore();
        var coordinator = new DockConfigurationCoordinator(store);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => coordinator.InitializeAsync(cancellation.Token));

        Assert.Equal(0, store.LoadCallCount);
        Assert.Equal(ShellConfigurationStatus.NotInitialized, coordinator.State.Status);
        await coordinator.DisposeAsync();
    }

    [Fact]
    public async Task ReloadAfterInvalidLoadCanRecoverLatestValidState()
    {
        var store = new FakeDockConfigurationStore();
        var validationError = new DockConfigurationValidationError(
            "INVALID_DATA",
            "apps",
            "初始配置无效。");
        store.EnqueueLoad(DockConfigurationLoadResult.Invalid(
            [validationError],
            new DockConfigurationStoreError(
                DockConfigurationStoreErrorCodes.InvalidData,
                "初始配置无效。")));
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(
            TestConfigurationFactory.WithOneApp("Recovered by reload"),
            6));

        await using var coordinator = new DockConfigurationCoordinator(store);
        var initialState = await coordinator.InitializeAsync();
        Assert.Equal(ShellConfigurationStatus.Invalid, initialState.Status);

        var reloadResult = await coordinator.ReloadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Loaded, reloadResult.Status);
        Assert.Equal(ShellConfigurationStatus.Loaded, coordinator.State.Status);
        Assert.True(coordinator.State.IsInitialized);
        Assert.Equal(6L, coordinator.State.Revision);
        Assert.Equal(
            "Recovered by reload",
            Assert.Single(coordinator.State.Configuration!.Apps).DisplayName);
    }
}
