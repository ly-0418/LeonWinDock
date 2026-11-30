using System.Reflection;
using LeonWinDock.Core.Apps;
using Xunit;

namespace LeonWinDock.Core.Tests.Apps;

public sealed class AppRuntimeContractsTests
{
    [Fact]
    public void EmptySnapshotIsStaleAndUnavailable()
    {
        var snapshot = AppRuntimeSnapshot.Empty;

        Assert.Empty(snapshot.Items);
        Assert.Equal(0, snapshot.Revision);
        Assert.True(snapshot.IsStale);
        Assert.Equal(AppRuntimeMonitorHealth.Unavailable, snapshot.Health);
    }

    [Fact]
    public void ItemStatePreservesWindowListAndCount()
    {
        var window = Window(1, 100, "Notepad", aumid: null);
        var observedAt = DateTimeOffset.UtcNow;
        var state = new AppRuntimeItemState(
            ItemIndex: 3,
            IsRunning: true,
            WindowCount: 1,
            Windows: [window],
            Status: AppRuntimeStatus.Running,
            Revision: 7,
            ObservedAt: observedAt);

        Assert.Equal(3, state.ItemIndex);
        Assert.True(state.IsRunning);
        Assert.Equal(1, state.WindowCount);
        Assert.Same(window, Assert.Single(state.Windows));
        Assert.Equal(AppRuntimeStatus.Running, state.Status);
        Assert.Equal(7, state.Revision);
        Assert.Equal(observedAt, state.ObservedAt);
    }

    [Fact]
    public void WindowCarriesPreviewFields()
    {
        var window = Window(
            42,
            4242,
            "Settings",
            aumid: "Windows.ImmersiveControlPanel_cw5n1h2txyewy!App");

        Assert.Equal(42, window.NativeHandle);
        Assert.Equal(4242, window.ProcessId);
        Assert.Equal("Settings", window.Title);
        Assert.Equal(new AppWindowBounds(10, 20, 300, 200), window.Bounds);
        Assert.True(window.IsMinimized);
        Assert.True(window.IsVisible);
        Assert.True(window.IsCloaked);
        Assert.Equal("Windows.ImmersiveControlPanel_cw5n1h2txyewy!App", window.Aumid);
    }

    [Fact]
    public void ChangedEventArgsExposesSnapshot()
    {
        var snapshot = new AppRuntimeSnapshot(
            Items: [],
            Revision: 3,
            ObservedAt: DateTimeOffset.UtcNow,
            IsStale: false,
            Health: AppRuntimeMonitorHealth.Healthy);

        var args = new AppRuntimeSnapshotChangedEventArgs(snapshot);

        Assert.Same(snapshot, args.Snapshot);
    }

    [Fact]
    public void ChangedEventArgsRejectsNullSnapshot()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AppRuntimeSnapshotChangedEventArgs(null!));
    }

    [Fact]
    public void ContractMethodsUseCancellationAndAsyncShapes()
    {
        var start = typeof(IAppRuntimeMonitor).GetMethod(nameof(IAppRuntimeMonitor.StartAsync));
        var stop = typeof(IAppRuntimeMonitor).GetMethod(nameof(IAppRuntimeMonitor.StopAsync));

        Assert.NotNull(start);
        Assert.NotNull(stop);
        Assert.Equal(typeof(Task), start.ReturnType);
        Assert.Equal(typeof(Task), stop.ReturnType);
        Assert.Equal(
            [typeof(IReadOnlyList<AppRuntimeTarget>), typeof(CancellationToken)],
            start.GetParameters().Select(parameter => parameter.ParameterType).ToArray());
        Assert.Equal(
            [typeof(CancellationToken)],
            stop.GetParameters().Select(parameter => parameter.ParameterType).ToArray());
    }

    [Fact]
    public void SnapshotPropertiesDoNotExposePublicSetters()
    {
        var properties = typeof(AppRuntimeSnapshot).GetProperties(BindingFlags.Instance | BindingFlags.Public);

        Assert.All(
            properties,
            property =>
            {
                var setter = property.GetSetMethod(nonPublic: true);
                var initOnly = setter?.ReturnParameter.GetRequiredCustomModifiers()
                    .Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)) == true;
                Assert.True(setter is null || setter.IsPrivate || initOnly);
            });
    }

    [Theory]
    [InlineData(AppRuntimeStatus.Unknown)]
    [InlineData(AppRuntimeStatus.Running)]
    [InlineData(AppRuntimeStatus.Stopped)]
    [InlineData(AppRuntimeStatus.Stale)]
    [InlineData(AppRuntimeStatus.Unavailable)]
    [InlineData(AppRuntimeStatus.Ambiguous)]
    [InlineData(AppRuntimeStatus.AccessDenied)]
    public void StatusValuesAreDefined(AppRuntimeStatus status)
    {
        Assert.True(Enum.IsDefined(status));
    }

    [Theory]
    [InlineData(AppRuntimeMonitorHealth.Healthy)]
    [InlineData(AppRuntimeMonitorHealth.HookDegraded)]
    [InlineData(AppRuntimeMonitorHealth.EnumerationDegraded)]
    [InlineData(AppRuntimeMonitorHealth.Unavailable)]
    public void HealthValuesAreDefined(AppRuntimeMonitorHealth health)
    {
        Assert.True(Enum.IsDefined(health));
    }

    private static AppRuntimeWindow Window(
        long handle,
        int processId,
        string title,
        string? aumid) =>
        new(
            NativeHandle: handle,
            ProcessId: processId,
            Title: title,
            Bounds: new AppWindowBounds(10, 20, 300, 200),
            IsMinimized: true,
            IsVisible: true,
            IsCloaked: true,
            Aumid: aumid);
}
