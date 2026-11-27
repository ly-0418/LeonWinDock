using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;
using LeonWinDock.Shell.Configuration;
using Xunit;

namespace LeonWinDock.Shell.Tests.Configuration;

public sealed class DockConfigurationCoordinatorSnapshotTests
{
    [Fact]
    public async Task SaveUsesSnapshotTakenBeforeAsynchronousWait()
    {
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(
            TestConfigurationFactory.WithOneApp("Initial"),
            2));

        await using var coordinator = new DockConfigurationCoordinator(store);
        await coordinator.InitializeAsync();

        var arguments = new List<string> { "--original" };
        var configuration = TestConfigurationFactory.WithOneApp("Mutable", arguments);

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

        var saveTask = coordinator.SaveAsync(configuration, 2);
        await saveStarted.Task;
        arguments.Add("--mutated-after-save-started");
        releaseSave.TrySetResult(true);
        var result = await saveTask;

        Assert.Equal(ShellConfigurationSaveStatus.Saved, result.Status);
        Assert.Equal(
            "--original",
            Assert.Single(store.SavedConfigurations[0]!.Apps[0].Launch.Arguments));
        Assert.Equal(
            "--original",
            Assert.Single(coordinator.State.Configuration!.Apps[0].Launch.Arguments));
    }

    [Fact]
    public async Task StateReturnsDefensiveCopiesThatCannotMutateCoordinator()
    {
        var initialArguments = new List<string> { "--original" };
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(
            TestConfigurationFactory.WithOneApp("Initial", initialArguments),
            2));
        await using var coordinator = new DockConfigurationCoordinator(store);
        await coordinator.InitializeAsync();

        var firstState = coordinator.State;
        var firstConfiguration = firstState.Configuration!;
        var applications = Assert.IsAssignableFrom<IList<AppItem>>(firstConfiguration.Apps);
        var argumentList = Assert.IsAssignableFrom<IList<string>>(
            firstConfiguration.Apps[0].Launch.Arguments);

        Assert.Throws<NotSupportedException>(() => applications.Clear());
        Assert.Throws<NotSupportedException>(() => argumentList.Clear());
        applications[0] = TestConfigurationFactory.CreateApp(
            TestConfigurationFactory.SecondAppId,
            "Mutated copy");
        initialArguments.Clear();

        var secondState = coordinator.State;
        Assert.Single(secondState.Configuration!.Apps);
        Assert.Equal(
            "Initial",
            secondState.Configuration.Apps[0].DisplayName);
        Assert.Equal(
            "--original",
            Assert.Single(secondState.Configuration.Apps[0].Launch.Arguments));
    }

    [Fact]
    public async Task SaveSuccessDoesNotLetCallerMutateShellStateAfterward()
    {
        var store = new FakeDockConfigurationStore();
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(
            TestConfigurationFactory.WithOneApp("Initial"),
            2));
        await using var coordinator = new DockConfigurationCoordinator(store);
        await coordinator.InitializeAsync();

        var arguments = new List<string> { "--original" };
        var configuration = TestConfigurationFactory.WithOneApp("Saved App", arguments);
        var result = await coordinator.SaveAsync(configuration, 2);

        Assert.Equal(ShellConfigurationSaveStatus.Saved, result.Status);
        arguments.Add("--mutated-after-save");

        var state = coordinator.State;
        Assert.Single(state.Configuration!.Apps);
        Assert.Equal("Saved App", state.Configuration.Apps[0].DisplayName);
        Assert.Equal(
            "--original",
            Assert.Single(state.Configuration.Apps[0].Launch.Arguments));
    }

    [Fact]
    public async Task SaveFailureDoesNotReplaceCurrentValidConfiguration()
    {
        var store = new FakeDockConfigurationStore();
        var initial = TestConfigurationFactory.WithOneApp("Initial");
        store.EnqueueLoad(DockConfigurationLoadResult.Loaded(initial, 2));
        await using var coordinator = new DockConfigurationCoordinator(store);
        await coordinator.InitializeAsync();

        var storeError = new DockConfigurationStoreError(
            DockConfigurationStoreErrorCodes.IoError,
            "不会替换当前配置。");
        store.EnqueueSave(DockConfigurationSaveResult.Failed(storeError));

        var result = await coordinator.SaveAsync(TestConfigurationFactory.WithTwoApps(), 2);

        Assert.Equal(ShellConfigurationSaveStatus.Failed, result.Status);
        Assert.Equal(2L, coordinator.State.Revision);
        Assert.Equal("Initial", Assert.Single(coordinator.State.Configuration!.Apps).DisplayName);
    }
}
