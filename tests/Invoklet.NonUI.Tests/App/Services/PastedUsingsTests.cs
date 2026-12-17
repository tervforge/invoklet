using Invoklet.Format.MdRun;
using Invoklet.Services;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class PastedUsingsTests
{
    [Fact]
    public void Leading_CSharpUsingsThenCode_TakesTheUsingsAndTheBlankLineAfterThem()
    {
        // Arrange
        const string text = "using Microsoft.Windows.AppNotifications;\r\nusing Microsoft.Windows.AppNotifications.Builder;\r\n\r\nvar x = 1;\r\n";

        // Act
        var (namespaces, length) = PastedUsings.Leading(text, MdRunLanguage.CSharp);

        // Assert
        Assert.Equal(["Microsoft.Windows.AppNotifications", "Microsoft.Windows.AppNotifications.Builder"], namespaces);
        Assert.Equal("var x = 1;\r\n", text[length..]);
    }

    [Fact]
    public void Leading_OnlyUsingsWithoutFinalNewline_TakesEverything()
    {
        // Arrange
        const string text = "using System.Text;\nglobal using System.Linq;";

        // Act
        var (namespaces, length) = PastedUsings.Leading(text, MdRunLanguage.CSharp);

        // Assert
        Assert.Equal(["System.Text", "System.Linq"], namespaces);
        Assert.Equal(text.Length, length);
    }

    [Theory]
    [InlineData("using static System.Math;\nusing System.Text;\n")]
    [InlineData("using Json = System.Text.Json;\n")]
    [InlineData("using (var s = File.OpenRead(path)) { }\n")]
    [InlineData("var x = 1;\nusing System.Text;\n")]
    public void Leading_CodeFirst_TakesNothing(string text)
    {
        // Act
        var (namespaces, length) = PastedUsings.Leading(text, MdRunLanguage.CSharp);

        // Assert
        Assert.Empty(namespaces);
        Assert.Equal(0, length);
    }

    [Fact]
    public void Leading_VbImports_TakesTheNamespaces()
    {
        // Arrange
        const string text = "Imports System.Text\nDim x = 1\n";

        // Act
        var (namespaces, length) = PastedUsings.Leading(text, MdRunLanguage.Vb);

        // Assert
        Assert.Equal(["System.Text"], namespaces);
        Assert.Equal("Dim x = 1\n", text[length..]);
    }
}
