using LeonWinDock.Core.Apps;
using LeonWinDock.Shell;
using Xunit;

namespace LeonWinDock.Shell.Tests;

public sealed class ShellIconBindingsTests
{
    private const string TerminalTarget = @"%LOCALAPPDATA%\Microsoft\WindowsApps\wt.exe";
    private const string TerminalAumid = "Microsoft.WindowsTerminal_8wekyb3d8bbwe!App";

    [Fact]
    public void PrototypeBindingsUseDistinctRealLaunchTargets()
    {
        var bindings = ShellIconBindings.CreatePrototype();

        Assert.Equal(4, bindings.Count);
        Assert.Equal(4, bindings.Select(binding => binding.LaunchTarget).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var notepad = bindings.Single(binding => binding.LaunchTarget == @"%SystemRoot%\System32\notepad.exe");
        var paint = bindings.Single(binding => binding.LaunchTarget == @"%LOCALAPPDATA%\Microsoft\WindowsApps\mspaint.exe");
        Assert.Equal(AppItemKind.PackagedApplication, notepad.ItemKind);
        Assert.Equal(AppIconSourceKind.PackagedApplication, notepad.Icon.Kind);
        Assert.Equal("Microsoft.WindowsNotepad_8wekyb3d8bbwe!App", notepad.Icon.Reference);

        Assert.Equal(AppItemKind.PackagedApplication, paint.ItemKind);
        Assert.Equal(AppIconSourceKind.PackagedApplication, paint.Icon.Kind);
        Assert.Equal("Microsoft.Paint_8wekyb3d8bbwe!App", paint.Icon.Reference);

        var explorer = bindings.Single(binding => binding.LaunchTarget == @"%SystemRoot%\explorer.exe");
        Assert.Equal(AppItemKind.Win32Application, explorer.ItemKind);
        Assert.Equal(AppIconSourceKind.Automatic, explorer.Icon.Kind);
        Assert.Null(explorer.Icon.Reference);

        var terminal = bindings.Single(binding => binding.LaunchTarget == TerminalTarget);
        Assert.Equal(AppItemKind.PackagedApplication, terminal.ItemKind);
        Assert.Equal(AppIconSourceKind.PackagedApplication, terminal.Icon.Kind);
        Assert.Equal(TerminalAumid, terminal.Icon.Reference);
        Assert.DoesNotContain(bindings, binding => binding.LaunchTarget.Contains("cmd.exe", StringComparison.OrdinalIgnoreCase));

        Assert.All(bindings, binding => Assert.False(string.IsNullOrWhiteSpace(binding.LaunchTarget)));
    }

    [Fact]
    public void PrototypeItemsAreTheSingleSourceForBindingsAndDescriptors()
    {
        var prototypes = ShellIconBindings.CreatePrototypeItems();

        Assert.Equal(4, prototypes.Count);
        Assert.Equal(ShellIconBindings.CreatePrototype(), prototypes.Select(item => item.Binding).ToArray());
        Assert.All(prototypes, item =>
        {
            Assert.Equal(item.Binding.LaunchTarget, item.Launch.Target);
            Assert.Equal(AppLaunchKind.Executable, item.Launch.Kind);
            Assert.Null(item.Launch.WorkingDirectory);
        });

        var terminal = prototypes.Single(item => item.Binding.LaunchTarget == TerminalTarget);
        Assert.Equal("终端", terminal.Title);
        Assert.Collection(
            terminal.Launch.Arguments,
            argument => Assert.Equal("-p", argument),
            argument => Assert.Equal("PowerShell", argument));

        Assert.All(
            prototypes.Where(item => item.Binding.LaunchTarget != TerminalTarget),
            item => Assert.Empty(item.Launch.Arguments));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    [InlineData(7)]
    public void MissingPrototypeIndexResolvesToNoOp(int index)
    {
        var prototypes = ShellIconBindings.CreatePrototypeItems();

        Assert.Null(ShellIconBindings.ResolveLaunch(prototypes, index));
    }

    [Fact]
    public void PackageIconSourcesKeepExecutableLaunchTargets()
    {
        var prototypes = ShellIconBindings.CreatePrototypeItems();
        var notepad = prototypes.Single(item => item.Binding.LaunchTarget == @"%SystemRoot%\System32\notepad.exe");
        var paint = prototypes.Single(item => item.Binding.LaunchTarget == @"%LOCALAPPDATA%\Microsoft\WindowsApps\mspaint.exe");
        var terminal = prototypes.Single(item => item.Binding.LaunchTarget == TerminalTarget);

        Assert.Equal(AppLaunchKind.Executable, notepad.Launch.Kind);
        Assert.Equal(@"%SystemRoot%\System32\notepad.exe", notepad.Launch.Target);
        Assert.Equal(AppLaunchKind.Executable, paint.Launch.Kind);
        Assert.Equal(@"%LOCALAPPDATA%\Microsoft\WindowsApps\mspaint.exe", paint.Launch.Target);
        Assert.Equal(AppLaunchKind.Executable, terminal.Launch.Kind);
        Assert.Equal(TerminalTarget, terminal.Launch.Target);
        Assert.NotEqual(notepad.Binding.Icon.Reference, notepad.Launch.Target);
        Assert.NotEqual(paint.Binding.Icon.Reference, paint.Launch.Target);
        Assert.NotEqual(terminal.Binding.Icon.Reference, terminal.Launch.Target);
    }

    [Fact]
    public void TerminalItemUsesWindowsTerminalPackageLogoAndPowerShellProfile()
    {
        var terminal = ShellIconBindings.CreatePrototypeItems()
            .Single(item => item.Binding.LaunchTarget == TerminalTarget);

        Assert.Equal("终端", terminal.Title);
        Assert.Equal(AppItemKind.PackagedApplication, terminal.Binding.ItemKind);
        Assert.Equal(AppIconSourceKind.PackagedApplication, terminal.Binding.Icon.Kind);
        Assert.Equal(TerminalAumid, terminal.Binding.Icon.Reference);
        Assert.Equal(AppLaunchKind.Executable, terminal.Launch.Kind);
        Assert.Equal(TerminalTarget, terminal.Launch.Target);
        Assert.Collection(
            terminal.Launch.Arguments,
            argument => Assert.Equal("-p", argument),
            argument => Assert.Equal("PowerShell", argument));
    }

    [Fact]
    public void ExistingPrototypeIndexResolvesToDescriptor()
    {
        var prototypes = ShellIconBindings.CreatePrototypeItems();

        var descriptor = ShellIconBindings.ResolveLaunch(prototypes, 0);

        Assert.NotNull(descriptor);
        Assert.Equal(@"%SystemRoot%\System32\notepad.exe", descriptor!.Target);
    }
}
