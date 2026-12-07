using Invoklet.Format.MdRun;
using Invoklet.Services;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class FrontMatterEditsTests
{
    [Fact]
    public void Fingerprint_NoHeader_IsEmpty()
    {
        // Arrange, Act
        var fingerprint = FrontMatterEdits.Fingerprint(null);

        // Assert
        Assert.Equal("", fingerprint);
    }

    [Fact]
    public void Fingerprint_NamespaceAdded_Changes()
    {
        // Arrange
        var frontMatter = new MdRunFrontMatter();
        var before = FrontMatterEdits.Fingerprint(frontMatter);

        // Act
        frontMatter.Namespaces = ["System.Text"];

        // Assert
        Assert.NotEqual(before, FrontMatterEdits.Fingerprint(frontMatter));
    }

    [Fact]
    public void AddNamespaces_SomeAlreadyImported_AddsOnlyTheNewOnes()
    {
        // Arrange
        var frontMatter = new MdRunFrontMatter { Namespaces = ["System.Text"] };

        // Act
        var added = FrontMatterEdits.AddNamespaces(frontMatter, ["System.Text", "System.Linq"]);

        // Assert
        Assert.True(added);
        Assert.Equal(["System.Text", "System.Linq"], frontMatter.Namespaces);
    }

    [Fact]
    public void AddNamespaces_AllAlreadyImported_ReportsNoChange()
    {
        // Arrange
        var frontMatter = new MdRunFrontMatter { Namespaces = ["System.Text"] };

        // Act
        var added = FrontMatterEdits.AddNamespaces(frontMatter, ["System.Text"]);

        // Assert
        Assert.False(added);
    }
}
