using LeonWinDock.Core;
using Xunit;

namespace LeonWinDock.Core.Tests;

public class LeonProductInfoTests
{
    [Fact]
    public void ProductNameIsNotEmpty()
    {
        Assert.False(string.IsNullOrWhiteSpace(LeonProductInfo.ProductName));
    }
}
