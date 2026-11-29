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
}
