using LeonWinDock.Core.Apps;
using Xunit;

namespace LeonWinDock.Core.Tests.Apps;

public sealed class AppItemTests
{
    [Fact]
    public void ValidAppItemPasses()
    {
        var item = AppItemTestData.CreateApp();

        Assert.Empty(AppItemValidator.Validate(item));
    }

    [Fact]
    public void EmptyIdIsRejected()
    {
        var item = AppItemTestData.CreateApp(id: new AppItemId(Guid.Empty));

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_ID_EMPTY", errors[0].Code);
        Assert.Equal("id", errors[0].FieldPath);
    }

    [Fact]
    public void NullDisplayNameIsRejected()
    {
        var item = AppItemTestData.CreateApp(displayName: null!);

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_DISPLAY_NAME_EMPTY", errors[0].Code);
        Assert.Equal("displayName", errors[0].FieldPath);
    }

    [Fact]
    public void WhitespaceDisplayNameIsRejected()
    {
        var item = AppItemTestData.CreateApp(displayName: "   ");

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_DISPLAY_NAME_EMPTY", errors[0].Code);
        Assert.Equal("displayName", errors[0].FieldPath);
    }

    [Fact]
    public void DisplayNameIsNotTrimmed()
    {
        var item = AppItemTestData.CreateApp(displayName: "  Example  ");

        Assert.Empty(AppItemValidator.Validate(item));
        Assert.Equal("  Example  ", item.DisplayName);
    }

    [Fact]
    public void InvalidItemKindIsRejected()
    {
        var item = AppItemTestData.CreateApp() with { Kind = (AppItemKind)999 };

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_KIND_INVALID", errors[0].Code);
        Assert.Equal("kind", errors[0].FieldPath);
    }

    [Fact]
    public void NullLaunchIsRejected()
    {
        var item = AppItemTestData.CreateApp() with { Launch = null! };

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_LAUNCH_NULL", errors[0].Code);
        Assert.Equal("launch", errors[0].FieldPath);
    }

    [Fact]
    public void InvalidLaunchKindIsRejected()
    {
        var item = AppItemTestData.CreateApp() with
        {
            Launch = AppItemTestData.CreateLaunch(AppLaunchKind.Executable) with
            {
                Kind = (AppLaunchKind)999,
            },
        };

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_LAUNCH_KIND_INVALID", errors[0].Code);
        Assert.Equal("launch.kind", errors[0].FieldPath);
    }

    [Fact]
    public void NullIconIsRejected()
    {
        var item = AppItemTestData.CreateApp() with { Icon = null! };

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_ICON_NULL", errors[0].Code);
        Assert.Equal("icon", errors[0].FieldPath);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsSystemPresetDoesNotChangeValidity(bool isSystemPreset)
    {
        var item = AppItemTestData.CreateApp(isSystemPreset: isSystemPreset);

        Assert.Empty(AppItemValidator.Validate(item));
    }

    [Theory]
    [InlineData(AppItemKind.Win32Application, AppLaunchKind.Executable)]
    [InlineData(AppItemKind.Shortcut, AppLaunchKind.ShortcutFile)]
    [InlineData(AppItemKind.PackagedApplication, AppLaunchKind.PackagedApplication)]
    [InlineData(AppItemKind.FileSystemItem, AppLaunchKind.FileSystemItem)]
    [InlineData(AppItemKind.BuiltInSystemItem, AppLaunchKind.BuiltInCommand)]
    public void AllCompatibleKindsPass(
        AppItemKind itemKind,
        AppLaunchKind launchKind)
    {
        var item = AppItemTestData.CreateApp(itemKind) with
        {
            Launch = AppItemTestData.CreateLaunch(
                launchKind,
                AppItemTestData.DefaultTarget(itemKind)),
        };

        Assert.Empty(AppItemValidator.Validate(item));
    }

    [Theory]
    [MemberData(nameof(IncompatibleCombinations))]
    public void AllIncompatibleKindsAreRejected(
        AppItemKind itemKind,
        AppLaunchKind launchKind)
    {
        var item = AppItemTestData.CreateApp(itemKind) with
        {
            Launch = AppItemTestData.CreateLaunch(launchKind),
        };

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_KIND_LAUNCH_MISMATCH", errors[0].Code);
        Assert.Equal("launch.kind", errors[0].FieldPath);
    }

    [Fact]
    public void NullAppItemIsRejectedWithoutThrowing()
    {
        var errors = AppItemValidator.Validate(null);

        Assert.Single(errors);
        Assert.Equal("APP_ITEM_NULL", errors[0].Code);
        Assert.Equal("$", errors[0].FieldPath);
    }

    public static IEnumerable<object[]> IncompatibleCombinations()
    {
        foreach (var itemKind in Enum.GetValues<AppItemKind>())
        {
            foreach (var launchKind in Enum.GetValues<AppLaunchKind>())
            {
                if (launchKind != AppItemTestData.CompatibleLaunchKind(itemKind))
                {
                    yield return new object[] { itemKind, launchKind };
                }
            }
        }
    }
}
