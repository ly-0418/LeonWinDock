using System.ComponentModel;
using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Apps;

public sealed class LaunchFailureMapperTests
{
    [Theory]
    [InlineData(2, AppLaunchFailureKind.SourceNotFound)]
    [InlineData(3, AppLaunchFailureKind.SourceNotFound)]
    [InlineData(5, AppLaunchFailureKind.AccessDenied)]
    [InlineData(11, AppLaunchFailureKind.InvalidExecutable)]
    [InlineData(193, AppLaunchFailureKind.InvalidExecutable)]
    [InlineData(216, AppLaunchFailureKind.InvalidExecutable)]
    [InlineData(87, AppLaunchFailureKind.InvalidRequest)]
    [InlineData(32, AppLaunchFailureKind.ProcessStartFailed)]
    public void Win32ErrorsMapAsSpecified(int nativeErrorCode, AppLaunchFailureKind expected)
    {
        var result = LaunchFailureMapper.MapWin32(nativeErrorCode, AppLaunchKind.Executable);

        Assert.Equal(expected, result.Failure!.Kind);
    }

    [Fact]
    public void SharingViolationIsInformationalTransient()
    {
        var result = LaunchFailureMapper.MapWin32(32, AppLaunchKind.Executable);

        Assert.True(result.Failure!.IsTransient);
    }

    [Theory]
    [InlineData(1155, 31, AppLaunchKind.ShortcutFile, AppLaunchFailureKind.ShellFailure)]
    [InlineData(2, 2, AppLaunchKind.ShortcutFile, AppLaunchFailureKind.SourceNotFound)]
    [InlineData(5, 5, AppLaunchKind.FileSystemItem, AppLaunchFailureKind.AccessDenied)]
    [InlineData(11, 31, AppLaunchKind.ShortcutFile, AppLaunchFailureKind.InvalidShortcut)]
    [InlineData(28, 31, AppLaunchKind.ShortcutFile, AppLaunchFailureKind.ShellFailure)]
    [InlineData(30, 31, AppLaunchKind.FileSystemItem, AppLaunchFailureKind.ShellFailure)]
    public void ShellErrorsMapAsSpecified(
        int lastError,
        int instApp,
        AppLaunchKind kind,
        AppLaunchFailureKind expected)
    {
        var result = LaunchFailureMapper.MapShell(lastError, instApp, kind);

        Assert.Equal(expected, result.Failure!.Kind);
    }

    [Theory]
    [InlineData(28)]
    [InlineData(30)]
    public void DdeBusyShellErrorsAreTransient(int lastError)
    {
        var result = LaunchFailureMapper.MapShell(lastError, 31, AppLaunchKind.ShortcutFile);

        Assert.True(result.Failure!.IsTransient);
    }

    [Theory]
    [InlineData(unchecked((int)0x80073CF1), AppLaunchFailureKind.PackageNotFound)]
    [InlineData(unchecked((int)0x80270254), AppLaunchFailureKind.PackageNotFound)]
    [InlineData(unchecked((int)0x80070490), AppLaunchFailureKind.PackageNotFound)]
    [InlineData(unchecked((int)0x80070002), AppLaunchFailureKind.SourceNotFound)]
    [InlineData(unchecked((int)0x80070005), AppLaunchFailureKind.AccessDenied)]
    [InlineData(unchecked((int)0x80070057), AppLaunchFailureKind.InvalidRequest)]
    [InlineData(unchecked((int)0x80010106), AppLaunchFailureKind.ComFailure)]
    [InlineData(unchecked((int)0x8001010E), AppLaunchFailureKind.ComFailure)]
    [InlineData(unchecked((int)0x800401F0), AppLaunchFailureKind.ComFailure)]
    [InlineData(unchecked((int)0x80004005), AppLaunchFailureKind.ComFailure)]
    [InlineData(unchecked((int)0x80004001), AppLaunchFailureKind.Unknown)]
    public void ActivationErrorsMapAsSpecified(int hresult, AppLaunchFailureKind expected)
    {
        var result = LaunchFailureMapper.MapActivation(hresult);

        Assert.Equal(expected, result.Failure!.Kind);
    }

    [Fact]
    public void Win32ExceptionUsesNativeErrorCode()
    {
        var result = LaunchFailureMapper.MapException(new Win32Exception(2), AppLaunchKind.Executable);

        Assert.Equal(AppLaunchFailureKind.SourceNotFound, result.Failure!.Kind);
    }

    [Fact]
    public void UnauthorizedAccessMapsToAccessDenied()
    {
        var result = LaunchFailureMapper.MapException(
            new UnauthorizedAccessException("denied"),
            AppLaunchKind.Executable);

        Assert.Equal(AppLaunchFailureKind.AccessDenied, result.Failure!.Kind);
    }

    [Fact]
    public void ComExceptionFromPackageActivationUsesActivationMapping()
    {
        var exception = Marshal.GetExceptionForHR(unchecked((int)0x80073CF1))!;
        var result = LaunchFailureMapper.MapException(
            exception,
            AppLaunchKind.PackagedApplication);

        Assert.Equal(AppLaunchFailureKind.PackageNotFound, result.Failure!.Kind);
    }

    [Fact]
    public void FailureMessagesDoNotContainTargetPath()
    {
        const string target = @"C:\very-secret-folder\secret.exe";
        var failure = LaunchFailureMapper.MapWin32(2, AppLaunchKind.Executable);

        Assert.DoesNotContain(target, failure.Failure!.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("error 2", failure.Failure.Message, StringComparison.Ordinal);
    }
}
