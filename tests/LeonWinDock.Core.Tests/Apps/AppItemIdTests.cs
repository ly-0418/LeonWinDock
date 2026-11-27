using LeonWinDock.Core.Apps;
using Xunit;

namespace LeonWinDock.Core.Tests.Apps;

public sealed class AppItemIdTests
{
    [Fact]
    public void EmptyGuidIsEmpty()
    {
        var id = new AppItemId(Guid.Empty);

        Assert.True(id.IsEmpty);
        Assert.Equal(Guid.Empty, id.Value);
    }

    [Fact]
    public void NonEmptyGuidIsNotEmpty()
    {
        var id = new AppItemId(Guid.NewGuid());

        Assert.False(id.IsEmpty);
    }

    [Fact]
    public void SameGuidProducesEqualIdsAndHashes()
    {
        var guid = Guid.NewGuid();
        var first = new AppItemId(guid);
        var second = new AppItemId(guid);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void DifferentGuidsProduceDifferentIds()
    {
        var first = new AppItemId(Guid.NewGuid());
        var second = new AppItemId(Guid.NewGuid());

        Assert.NotEqual(first, second);
    }

    [Fact]
    public void NewDoesNotReturnEmptyId()
    {
        Assert.False(AppItemId.New().IsEmpty);
    }

    [Fact]
    public void ToStringUsesDFormat()
    {
        var guid = Guid.NewGuid();
        var id = new AppItemId(guid);

        Assert.Equal(guid.ToString("D"), id.ToString());
    }
}
