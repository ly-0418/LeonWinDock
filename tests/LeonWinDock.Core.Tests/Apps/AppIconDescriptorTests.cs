using LeonWinDock.Core.Apps;
using Xunit;

namespace LeonWinDock.Core.Tests.Apps;

public sealed class AppIconDescriptorTests
{
    [Fact]
    public void DefaultAutomaticIconIsValid()
    {
        var item = AppItemTestData.CreateApp();

        Assert.Empty(AppItemValidator.Validate(item));
        Assert.Equal(AppIconSourceKind.Automatic, item.Icon.Kind);
        Assert.Null(item.Icon.Reference);
    }

    [Fact]
    public void AutomaticIconRejectsReference()
    {
        var item = AppItemTestData.CreateApp() with
        {
            Icon = new AppIconDescriptor { Reference = @"C:\Icons\custom.ico" },
        };

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_ICON_REFERENCE_NOT_NULL", errors[0].Code);
        Assert.Equal("icon.reference", errors[0].FieldPath);
    }

    [Theory]
    [InlineData(AppIconSourceKind.Executable)]
    [InlineData(AppIconSourceKind.Shortcut)]
    [InlineData(AppIconSourceKind.PackagedApplication)]
    [InlineData(AppIconSourceKind.File)]
    [InlineData(AppIconSourceKind.BuiltIn)]
    public void NonAutomaticIconRejectsNullReference(AppIconSourceKind iconKind)
    {
        var item = AppItemTestData.CreateApp() with
        {
            Icon = new AppIconDescriptor { Kind = iconKind },
        };

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_ICON_REFERENCE_EMPTY", errors[0].Code);
        Assert.Equal("icon.reference", errors[0].FieldPath);
    }

    [Theory]
    [InlineData(AppIconSourceKind.Executable)]
    [InlineData(AppIconSourceKind.Shortcut)]
    [InlineData(AppIconSourceKind.PackagedApplication)]
    [InlineData(AppIconSourceKind.File)]
    [InlineData(AppIconSourceKind.BuiltIn)]
    public void NonAutomaticIconRejectsWhitespaceReference(AppIconSourceKind iconKind)
    {
        var item = AppItemTestData.CreateApp() with
        {
            Icon = new AppIconDescriptor
            {
                Kind = iconKind,
                Reference = "   ",
            },
        };

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_ICON_REFERENCE_EMPTY", errors[0].Code);
        Assert.Equal("icon.reference", errors[0].FieldPath);
    }

    [Theory]
    [InlineData(AppIconSourceKind.Executable, @"C:\Apps\Sample.exe")]
    [InlineData(AppIconSourceKind.Shortcut, @"C:\Apps\Sample.lnk")]
    [InlineData(AppIconSourceKind.PackagedApplication, "Contoso.Sample_8wekyb3d8bbwe!App")]
    [InlineData(AppIconSourceKind.File, @"C:\Icons\custom.ico")]
    [InlineData(AppIconSourceKind.BuiltIn, "system.settings")]
    public void NonAutomaticIconWithReferenceIsValid(
        AppIconSourceKind iconKind,
        string reference)
    {
        var item = AppItemTestData.CreateApp() with
        {
            Icon = new AppIconDescriptor
            {
                Kind = iconKind,
                Reference = reference,
            },
        };

        Assert.Empty(AppItemValidator.Validate(item));
    }

    [Fact]
    public void InvalidIconKindIsRejected()
    {
        var item = AppItemTestData.CreateApp() with
        {
            Icon = new AppIconDescriptor { Kind = (AppIconSourceKind)999 },
        };

        var errors = AppItemValidator.Validate(item);

        Assert.Single(errors);
        Assert.Equal("APP_ICON_KIND_INVALID", errors[0].Code);
        Assert.Equal("icon.kind", errors[0].FieldPath);
    }

    [Fact]
    public void ValidatorDoesNotModifyReference()
    {
        const string reference = @" C:\Icons\custom.ico ";
        var item = AppItemTestData.CreateApp() with
        {
            Icon = new AppIconDescriptor
            {
                Kind = AppIconSourceKind.File,
                Reference = reference,
            },
        };

        Assert.Empty(AppItemValidator.Validate(item));
        Assert.Equal(reference, item.Icon.Reference);
    }
}
