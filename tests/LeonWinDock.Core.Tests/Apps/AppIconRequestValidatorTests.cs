using LeonWinDock.Core.Apps;
using Xunit;

namespace LeonWinDock.Core.Tests.Apps;

public sealed class AppIconRequestValidatorTests
{
    [Fact]
    public void AutomaticReferenceMustBeNull()
    {
        var request = ValidRequest() with
        {
            Icon = new AppIconDescriptor { Reference = @"C:\Icons\custom.ico" },
        };

        var failure = AppIconRequestValidator.ValidateRequest(request);

        Assert.NotNull(failure);
        Assert.Equal(AppIconFailureKind.InvalidRequest, failure!.Kind);
        Assert.Contains("Reference", failure.Message);
    }

    [Theory]
    [InlineData(AppIconSourceKind.Executable)]
    [InlineData(AppIconSourceKind.Shortcut)]
    [InlineData(AppIconSourceKind.PackagedApplication)]
    [InlineData(AppIconSourceKind.File)]
    [InlineData(AppIconSourceKind.BuiltIn)]
    public void NonAutomaticReferenceMustNotBeBlank(AppIconSourceKind kind)
    {
        var request = ValidRequest() with
        {
            Icon = new AppIconDescriptor { Kind = kind, Reference = "   " },
        };

        var failure = AppIconRequestValidator.ValidateRequest(request);

        Assert.NotNull(failure);
        Assert.Equal(AppIconFailureKind.InvalidRequest, failure!.Kind);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(257)]
    public void TargetSizeOutsideRangeIsInvalid(int targetPixelSize)
    {
        var failure = AppIconRequestValidator.ValidateRequest(
            ValidRequest() with { TargetPixelSize = targetPixelSize });

        Assert.NotNull(failure);
        Assert.Equal(AppIconFailureKind.InvalidRequest, failure!.Kind);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(32)]
    [InlineData(64)]
    [InlineData(256)]
    public void TargetSizeWithinRangeIsValid(int targetPixelSize)
    {
        var failure = AppIconRequestValidator.ValidateRequest(
            ValidRequest() with { TargetPixelSize = targetPixelSize });

        Assert.Null(failure);
    }

    [Theory]
    [InlineData(AppItemKind.Win32Application, AppIconSourceKind.Shortcut)]
    [InlineData(AppItemKind.Win32Application, AppIconSourceKind.File)]
    [InlineData(AppItemKind.Shortcut, AppIconSourceKind.Executable)]
    [InlineData(AppItemKind.PackagedApplication, AppIconSourceKind.Executable)]
    [InlineData(AppItemKind.FileSystemItem, AppIconSourceKind.PackagedApplication)]
    [InlineData(AppItemKind.BuiltInSystemItem, AppIconSourceKind.File)]
    public void IconKindMustMatchItemKind(AppItemKind itemKind, AppIconSourceKind iconKind)
    {
        var request = ValidRequest() with
        {
            ItemKind = itemKind,
            Icon = new AppIconDescriptor { Kind = iconKind, Reference = "reference" },
        };

        var failure = AppIconRequestValidator.ValidateRequest(request);

        Assert.NotNull(failure);
        Assert.Equal(AppIconFailureKind.InvalidRequest, failure!.Kind);
        Assert.Contains("不匹配", failure.Message);
    }

    [Fact]
    public void AutomaticIconMatchesAnyItemKind()
    {
        foreach (var itemKind in Enum.GetValues<AppItemKind>())
        {
            var request = ValidRequest() with
            {
                ItemKind = itemKind,
                Icon = new AppIconDescriptor(),
            };

            Assert.Null(AppIconRequestValidator.ValidateRequest(request));
        }
    }

    [Fact]
    public void ResultCannotContainBothAssetAndFailure()
    {
        var result = new AppIconResult
        {
            Asset = ValidAsset(),
            Failure = new AppIconFailure
            {
                Kind = AppIconFailureKind.NoIcon,
                Message = "no icon",
            },
        };

        var failure = AppIconRequestValidator.ValidateResult(result);

        Assert.NotNull(failure);
        Assert.Equal(AppIconFailureKind.InvalidRequest, failure!.Kind);
    }

    [Fact]
    public void ResultCannotContainNeitherAssetNorFailure()
    {
        var failure = AppIconRequestValidator.ValidateResult(new AppIconResult());

        Assert.NotNull(failure);
        Assert.Equal(AppIconFailureKind.InvalidRequest, failure!.Kind);
    }

    [Fact]
    public void AssetIsPngAndSquare()
    {
        Assert.Null(AppIconRequestValidator.ValidateAsset(ValidAsset()));

        var nonSquare = ValidAsset() with { PixelHeight = 32 };
        Assert.NotNull(AppIconRequestValidator.ValidateAsset(nonSquare));

        var empty = ValidAsset() with { EncodedImage = ReadOnlyMemory<byte>.Empty };
        Assert.NotNull(AppIconRequestValidator.ValidateAsset(empty));
    }

    [Fact]
    public void FailureKindMustBeDefinedAndMessagePresent()
    {
        Assert.Null(AppIconRequestValidator.ValidateFailure(new AppIconFailure
        {
            Kind = AppIconFailureKind.NoIcon,
            Message = "no icon",
        }));

        Assert.NotNull(AppIconRequestValidator.ValidateFailure(new AppIconFailure
        {
            Kind = (AppIconFailureKind)999,
            Message = "invalid",
        }));

        Assert.NotNull(AppIconRequestValidator.ValidateFailure(new AppIconFailure
        {
            Kind = AppIconFailureKind.NoIcon,
            Message = " ",
        }));
    }

    private static AppIconRequest ValidRequest() =>
        new()
        {
            ItemKind = AppItemKind.Win32Application,
            Icon = new AppIconDescriptor(),
            LaunchTarget = @"C:\Windows\notepad.exe",
            TargetPixelSize = 64,
        };

    private static AppIconAsset ValidAsset() =>
        new()
        {
            EncodedImage = new byte[] { 1, 2, 3 },
            Format = AppIconImageFormat.Png,
            PixelWidth = 64,
            PixelHeight = 64,
        };
}
