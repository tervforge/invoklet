using Invoklet.Sandbox.Windows;
using Xunit;

namespace Invoklet.Sandbox.Tests.Windows;

[Trait("Platform", "Independent")]
public sealed class WindowsEnvironmentBlockTests
{
    [Fact]
    public void Build_Variables_AreSortedWithoutCaseAndEndWithTwoNulls()
    {
        // Arrange
        var environment = new Dictionary<string, string?> { ["b"] = "2", ["A"] = "1", ["Gone"] = null };

        // Act
        var block = WindowsEnvironmentBlock.Build(environment, []);

        // Assert
        Assert.Equal("A=1\0b=2\0\0", block);
    }

    [Fact]
    public void Build_Override_ReplacesTheVariableWhateverItsCase()
    {
        // Arrange
        var environment = new Dictionary<string, string?> { ["Temp"] = @"C:\Users\me\Temp" };

        // Act
        var block = WindowsEnvironmentBlock.Build(environment, [new("TEMP", @"C:\run")]);

        // Assert
        Assert.Equal("Temp=C:\\run\0\0", block);
    }

    [Fact]
    public void Build_NoVariables_IsTwoNulls()
    {
        // Act
        var block = WindowsEnvironmentBlock.Build([], []);

        // Assert
        Assert.Equal("\0\0", block);
    }
}
