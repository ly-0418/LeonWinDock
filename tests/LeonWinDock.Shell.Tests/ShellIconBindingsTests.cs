using LeonWinDock.Core.Apps;
using LeonWinDock.Shell;
using Xunit;

namespace LeonWinDock.Shell.Tests;

public sealed class ShellIconBindingsTests
{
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

        Assert.All(
            bindings.Where(binding => binding.LaunchTarget.Contains("explorer.exe", StringComparison.OrdinalIgnoreCase)
                || binding.LaunchTarget.Contains("cmd.exe", StringComparison.OrdinalIgnoreCase)),
            binding =>
            {
                Assert.Equal(AppItemKind.Win32Application, binding.ItemKind);
                Assert.Equal(AppIconSourceKind.Automatic, binding.Icon.Kind);
                Assert.Null(binding.Icon.Reference);
            });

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
            Assert.Empty(item.Launch.Arguments);
            Assert.Null(item.Launch.WorkingDirectory);
        });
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

        Assert.Equal(AppLaunchKind.Executable, notepad.Launch.Kind);
        Assert.Equal(@"%SystemRoot%\System32\notepad.exe", notepad.Launch.Target);
        Assert.Equal(AppLaunchKind.Executable, paint.Launch.Kind);
        Assert.Equal(@"%LOCALAPPDATA%\Microsoft\WindowsApps\mspaint.exe", paint.Launch.Target);
        Assert.NotEqual(notepad.Binding.Icon.Reference, notepad.Launch.Target);
        Assert.NotEqual(paint.Binding.Icon.Reference, paint.Launch.Target);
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
