using LeonWinDock.Platform.Windows;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests;

public class WindowsPlatformInfoTests
{
    [Fact]
    public void DescribeReturnsNonEmptyText()
    {
        Assert.False(string.IsNullOrWhiteSpace(WindowsPlatformInfo.Describe()));
    }
}
