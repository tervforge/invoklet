using Invoklet.Sandbox.Windows;
using Xunit;

namespace Invoklet.Sandbox.Tests.Windows;

[Trait("Platform", "Independent")]
public sealed class WindowsCommandLineTests
{
    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("two words", "\"two words\"")]
    [InlineData("", "\"\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [InlineData(@"C:\a b\", "\"C:\\a b\\\\\"")]
    [InlineData(@"a\\""b", "\"a\\\\\\\\\\\"b\"")]
    [InlineData(@"no\space\", @"no\space\")]
    public void Build_Argument_IsQuotedSoItSplitsBack(string argument, string expected)
    {
        // Arrange
        const string program = @"C:\dotnet\dotnet.exe";

        // Act
        var line = WindowsCommandLine.Build(program, [argument]);

        // Assert
        Assert.Equal(program + " " + expected, line);
    }

    [Fact]
    public void Build_ProgramWithSpace_IsQuoted()
    {
        // Arrange
        const string program = @"C:\Program Files\dotnet\dotnet.exe";

        // Act
        var line = WindowsCommandLine.Build(program, ["probe.dll", "read"]);

        // Assert
        Assert.Equal("\"C:\\Program Files\\dotnet\\dotnet.exe\" probe.dll read", line);
    }
}
