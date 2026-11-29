using LeonWinDock.Core.Apps;
using LeonWinDock.Shell;
using Xunit;

namespace LeonWinDock.Shell.Tests;

public sealed class ShellIconBindingsTests
{
    [Fact]
    public void PrototypeBindingsUseDistinctRealWin32Targets()
    {
        var bindings = ShellIconBindings.CreatePrototype();

        Assert.Equal(4, bindings.Count);
        Assert.Equal(4, bindings.Select(binding => binding.LaunchTarget).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(bindings, binding =>
        {
            Assert.Equal(AppItemKind.Win32Application, binding.ItemKind);
            Assert.False(string.IsNullOrWhiteSpace(binding.LaunchTarget));
            Assert.Null(binding.Icon.Reference);
        });

        Assert.Contains(
            bindings,
            binding => binding.LaunchTarget == @"%LOCALAPPDATA%\Microsoft\WindowsApps\mspaint.exe");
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
    public void ExistingPrototypeIndexResolvesToDescriptor()
    {
        var prototypes = ShellIconBindings.CreatePrototypeItems();

        var descriptor = ShellIconBindings.ResolveLaunch(prototypes, 0);

        Assert.NotNull(descriptor);
        Assert.Equal(@"%SystemRoot%\System32\notepad.exe", descriptor!.Target);
    }
}
