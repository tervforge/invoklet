using System.Globalization;
using Invoklet.Services;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

public sealed class RunElapsedTests
{
    [Theory]
    [InlineData(250, "250 ms")]
    [InlineData(1500, "1.50 s")]
    [InlineData(125_000, "2m 5s")]
    public void Finished_Duration_IsShownInItsUnit(int milliseconds, string expected)
    {
        // Arrange
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        try
        {
            // Act
            var text = RunElapsed.Finished(TimeSpan.FromMilliseconds(milliseconds));

            // Assert
            Assert.Equal(expected, text);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void Running_Duration_IsWholeSeconds()
    {
        // Arrange, Act
        var text = RunElapsed.Running(TimeSpan.FromMilliseconds(4_900));

        // Assert
        Assert.Equal("4 s", text);
    }
}
