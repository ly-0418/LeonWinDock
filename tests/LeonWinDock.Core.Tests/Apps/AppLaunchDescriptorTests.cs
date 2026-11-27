using LeonWinDock.Core.Apps;
using Xunit;

namespace LeonWinDock.Core.Tests.Apps;

public sealed class AppLaunchDescriptorTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyOrWhitespaceTargetIsRejected(string target)
    {
        var launch = AppItemTestData.CreateLaunch(AppLaunchKind.Executable, target: target);

        var errors = AssertLaunchErrors(AppLaunchKind.Executable, launch);

        Assert.Single(errors);
        Assert.Equal("APP_TARGET_EMPTY", errors[0].Code);
        Assert.Equal("launch.target", errors[0].FieldPath);
    }

    [Fact]
    public void NullTargetIsRejected()
    {
        var launch = AppItemTestData.CreateLaunch(AppLaunchKind.Executable, target: null!);

        var errors = AssertLaunchErrors(AppLaunchKind.Executable, launch);

        Assert.Single(errors);
        Assert.Equal("APP_TARGET_EMPTY", errors[0].Code);
        Assert.Equal("launch.target", errors[0].FieldPath);
    }

    [Fact]
    public void EmptyArgumentsAreValid()
    {
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.Executable,
            arguments: Array.Empty<string>());

        Assert.Empty(AssertLaunchErrors(AppLaunchKind.Executable, launch));
    }

    [Fact]
    public void NullArgumentsAreRejected()
    {
        var launch = AppItemTestData.CreateLaunch(AppLaunchKind.Executable) with
        {
            Arguments = null!,
        };

        var errors = AssertLaunchErrors(AppLaunchKind.Executable, launch);

        Assert.Single(errors);
        Assert.Equal("APP_ARGUMENTS_NULL", errors[0].Code);
        Assert.Equal("launch.arguments", errors[0].FieldPath);
    }

    [Fact]
    public void NullArgumentElementIsRejected()
    {
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.Executable,
            arguments: new string[] { "first", null!, "third" });

        var errors = AssertLaunchErrors(AppLaunchKind.Executable, launch);

        Assert.Single(errors);
        Assert.Equal("APP_ARGUMENT_NULL", errors[0].Code);
        Assert.Equal("launch.arguments[1]", errors[0].FieldPath);
    }

    [Fact]
    public void EmptyStringArgumentIsAllowed()
    {
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.Executable,
            arguments: [""]);

        Assert.Empty(AssertLaunchErrors(AppLaunchKind.Executable, launch));
    }

    [Fact]
    public void ArgumentOrderAndBoundariesArePreserved()
    {
        var arguments = new List<string>
        {
            "--flag",
            "value with spaces",
            "\"quoted value\"",
            "",
        };
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.Executable,
            arguments: arguments);

        Assert.Empty(AssertLaunchErrors(AppLaunchKind.Executable, launch));
        Assert.Same(arguments, launch.Arguments);
        Assert.Equal(arguments, launch.Arguments);
    }

    [Theory]
    [InlineData(AppLaunchKind.ShortcutFile)]
    [InlineData(AppLaunchKind.FileSystemItem)]
    [InlineData(AppLaunchKind.BuiltInCommand)]
    public void ArgumentsAreRejectedForKindsThatDoNotAllowThem(AppLaunchKind launchKind)
    {
        var launch = AppItemTestData.CreateLaunch(
            launchKind,
            arguments: ["one", "two"]);

        var errors = AssertLaunchErrors(launchKind, launch);

        Assert.Single(errors);
        Assert.Equal("APP_ARGUMENTS_NOT_ALLOWED", errors[0].Code);
        Assert.Equal("launch.arguments", errors[0].FieldPath);
    }

    [Fact]
    public void PackagedApplicationRejectsMoreThanOneArgument()
    {
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.PackagedApplication,
            arguments: ["first", "second"]);

        var errors = AssertLaunchErrors(AppLaunchKind.PackagedApplication, launch);

        Assert.Single(errors);
        Assert.Equal("APP_ARGUMENTS_COUNT", errors[0].Code);
        Assert.Equal("launch.arguments", errors[0].FieldPath);
    }

    [Fact]
    public void PackagedApplicationAllowsOneArgument()
    {
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.PackagedApplication,
            arguments: ["activation-token"]);

        Assert.Empty(AssertLaunchErrors(AppLaunchKind.PackagedApplication, launch));
    }

    [Fact]
    public void ExecutableAllowsMultipleArguments()
    {
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.Executable,
            arguments: ["one", "two", "three"]);

        Assert.Empty(AssertLaunchErrors(AppLaunchKind.Executable, launch));
    }

    [Fact]
    public void ExecutableAllowsWorkingDirectory()
    {
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.Executable,
            workingDirectory: @"C:\Apps");

        Assert.Empty(AssertLaunchErrors(AppLaunchKind.Executable, launch));
    }

    [Fact]
    public void ExecutableRejectsWhitespaceWorkingDirectory()
    {
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.Executable,
            workingDirectory: "   ");

        var errors = AssertLaunchErrors(AppLaunchKind.Executable, launch);

        Assert.Single(errors);
        Assert.Equal("APP_WORKING_DIRECTORY_EMPTY", errors[0].Code);
        Assert.Equal("launch.workingDirectory", errors[0].FieldPath);
    }

    [Theory]
    [InlineData(AppLaunchKind.ShortcutFile)]
    [InlineData(AppLaunchKind.PackagedApplication)]
    [InlineData(AppLaunchKind.FileSystemItem)]
    [InlineData(AppLaunchKind.BuiltInCommand)]
    public void WorkingDirectoryIsRejectedForOtherLaunchKinds(AppLaunchKind launchKind)
    {
        var launch = AppItemTestData.CreateLaunch(
            launchKind,
            workingDirectory: @"C:\Apps");

        var errors = AssertLaunchErrors(launchKind, launch);

        Assert.Single(errors);
        Assert.Equal("APP_WORKING_DIRECTORY_NOT_ALLOWED", errors[0].Code);
        Assert.Equal("launch.workingDirectory", errors[0].FieldPath);
    }

    [Fact]
    public void MissingPathStillPassesStructuralValidation()
    {
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.Executable,
            target: @"Z:\definitely-missing\sample.exe",
            workingDirectory: @"Z:\definitely-missing");

        Assert.Empty(AssertLaunchErrors(AppLaunchKind.Executable, launch));
    }

    [Fact]
    public void ValidatorDoesNotModifyArguments()
    {
        var arguments = new List<string> { "alpha", "beta gamma" };
        var launch = AppItemTestData.CreateLaunch(
            AppLaunchKind.Executable,
            arguments: arguments);

        Assert.Empty(AssertLaunchErrors(AppLaunchKind.Executable, launch));
        Assert.Equal(2, arguments.Count);
        Assert.Equal("alpha", arguments[0]);
        Assert.Equal("beta gamma", arguments[1]);
        Assert.Same(arguments, launch.Arguments);
    }

    private static IReadOnlyList<DockConfigurationValidationError> AssertLaunchErrors(
        AppLaunchKind launchKind,
        AppLaunchDescriptor launch)
    {
        var item = AppItemTestData.CreateApp(
            AppItemTestData.CompatibleAppKind(launchKind)) with
        {
            Launch = launch,
        };
        return AppItemValidator.Validate(item);
    }
}
