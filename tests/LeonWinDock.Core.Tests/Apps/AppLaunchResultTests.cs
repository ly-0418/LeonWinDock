using System.Reflection;
using LeonWinDock.Core.Apps;
using Xunit;

namespace LeonWinDock.Core.Tests.Apps;

public sealed class AppLaunchResultTests
{
    [Fact]
    public void StartedWithPidHasExpectedShape()
    {
        var result = AppLaunchResult.Started(1234);

        Assert.Equal(AppLaunchStatus.Started, result.Status);
        Assert.Equal(1234, result.ProcessId);
        Assert.Null(result.Failure);
        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void StartedWithNullPidIsAllowed()
    {
        var result = AppLaunchResult.Started();

        Assert.Equal(AppLaunchStatus.Started, result.Status);
        Assert.Null(result.ProcessId);
        Assert.Null(result.Failure);
        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void StartedRejectsNonPositivePid(int processId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AppLaunchResult.Started(processId));
    }

    [Fact]
    public void FailedHasExpectedShape()
    {
        var failure = Failure(AppLaunchFailureKind.SourceNotFound);

        var result = AppLaunchResult.Failed(failure);

        Assert.Equal(AppLaunchStatus.Failed, result.Status);
        Assert.Null(result.ProcessId);
        Assert.Same(failure, result.Failure);
        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void FailedRejectsNullFailure()
    {
        Assert.Throws<ArgumentNullException>(() => AppLaunchResult.Failed(null!));
    }

    [Fact]
    public void FailedRejectsUnsupportedKind()
    {
        Assert.Throws<ArgumentException>(
            () => AppLaunchResult.Failed(Failure(AppLaunchFailureKind.Unsupported)));
    }

    [Fact]
    public void FailedRejectsUndefinedKind()
    {
        var failure = new AppLaunchFailure
        {
            Kind = (AppLaunchFailureKind)999,
            Message = "bad kind",
        };

        Assert.Throws<ArgumentException>(() => AppLaunchResult.Failed(failure));
    }

    [Fact]
    public void FailedRejectsEmptyMessage()
    {
        var failure = new AppLaunchFailure
        {
            Kind = AppLaunchFailureKind.Unknown,
            Message = " ",
        };

        Assert.Throws<ArgumentException>(() => AppLaunchResult.Failed(failure));
    }

    [Fact]
    public void UnsupportedHasExpectedShape()
    {
        var result = AppLaunchResult.Unsupported("BuiltInCommand 尚未实现。");

        Assert.Equal(AppLaunchStatus.Unsupported, result.Status);
        Assert.Null(result.ProcessId);
        Assert.NotNull(result.Failure);
        Assert.Equal(AppLaunchFailureKind.Unsupported, result.Failure!.Kind);
        Assert.Contains("BuiltInCommand", result.Failure.Message, StringComparison.Ordinal);
        Assert.False(result.IsSuccess);
    }

    [Fact]
    public void UnsupportedRejectsEmptyMessage()
    {
        Assert.Throws<ArgumentException>(() => AppLaunchResult.Unsupported("  "));
    }

    [Fact]
    public void ResultPropertiesDoNotExposePublicSetters()
    {
        var properties = typeof(AppLaunchResult).GetProperties(BindingFlags.Instance | BindingFlags.Public);

        Assert.All(
            properties,
            property =>
            {
                var setter = property.GetSetMethod(nonPublic: true);
                Assert.True(setter is null || setter.IsPrivate);
            });
    }

    [Fact]
    public void FailurePropertiesAreInitOnlyAndRequired()
    {
        var properties = typeof(AppLaunchFailure).GetProperties(BindingFlags.Instance | BindingFlags.Public);

        Assert.All(
            properties,
            property =>
            {
                var setter = property.GetSetMethod(nonPublic: true);
                Assert.NotNull(setter);
                Assert.Equal(MethodAttributes.Public, setter.Attributes & MethodAttributes.MemberAccessMask);
            });
    }

    [Fact]
    public void LauncherContractIsAsyncAndAcceptsCancellationToken()
    {
        var method = typeof(IAppLauncher).GetMethod(nameof(IAppLauncher.LaunchAsync));

        Assert.NotNull(method);
        Assert.Equal(typeof(Task<AppLaunchResult>), method.ReturnType);
        Assert.Equal(
            [typeof(AppLaunchDescriptor), typeof(CancellationToken)],
            method.GetParameters().Select(parameter => parameter.ParameterType).ToArray());
    }

    private static AppLaunchFailure Failure(AppLaunchFailureKind kind) =>
        new()
        {
            Kind = kind,
            Message = $"failure: {kind}",
        };
}
