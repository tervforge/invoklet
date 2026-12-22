using Invoklet.Services;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class RunEndNoticeTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Window_CancelledOrAWindowInFront_IsNotAnnounced(bool cancelled, bool anyWindowActive)
    {
        // Act
        var window = RunEndNotice.Window(cancelled, anyWindowActive, "tab", "main");

        // Assert
        Assert.Null(window);
    }

    [Fact]
    public void Window_InTheBackground_IsTheTabsOwn()
    {
        // Act
        var window = RunEndNotice.Window(false, false, "detached", "main");

        // Assert
        Assert.Equal("detached", window);
    }

    [Fact]
    public void Window_ATabNotSelected_IsTheMainWindow()
    {
        // Act: the control of a tab that isn't shown has no window of its own
        var window = RunEndNotice.Window<string>(false, false, null, "main");

        // Assert
        Assert.Equal("main", window);
    }
}
