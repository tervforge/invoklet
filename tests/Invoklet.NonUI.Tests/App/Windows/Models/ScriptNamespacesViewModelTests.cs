using Invoklet.NonUI.Tests.App.Windows.Models.Fixtures;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Windows.Models;

public sealed class ScriptNamespacesViewModelTests
{
    [Fact]
    public void Load_ScriptWithImports_ShowsOneNamespacePerLine()
    {
        // Arrange
        var fixture = new ScriptNamespacesViewModelFixture();

        // Act
        var sut = fixture.CreateSut(ScriptNamespacesViewModelFixture.CreateFrontMatter("System.Linq", "System.Text.Json"));

        // Assert
        Assert.Equal($"System.Linq{Environment.NewLine}System.Text.Json", sut.Text);
        Assert.True(sut.IsEnabled);
        Assert.False(sut.HasChanges);
    }

    [Fact]
    public void Text_LineThatIsNotANamespace_ShowsTheErrorAndCountsAsAnEdit()
    {
        // Arrange
        var fixture = new ScriptNamespacesViewModelFixture();
        var sut = fixture.CreateSut(ScriptNamespacesViewModelFixture.CreateFrontMatter());

        // Act
        sut.Text = "System.Linq\nSystem Text";

        // Assert
        Assert.Equal("\"System Text\" is not a namespace. Enter one namespace per line, e.g. System.Text.Json.", sut.Error);
        Assert.Equal(1, fixture.Edits);
    }

    [Fact]
    public void ApplyTo_PastedUsings_WritesTheNamespaces()
    {
        // Arrange
        var fixture = new ScriptNamespacesViewModelFixture();
        var frontMatter = ScriptNamespacesViewModelFixture.CreateFrontMatter("System.Linq");
        var sut = fixture.CreateSut(frontMatter);
        sut.Text = "System.Linq\nglobal using System.Text.Json;";

        // Act
        sut.ApplyTo(frontMatter);

        // Assert
        Assert.Equal(["System.Linq", "System.Text.Json"], frontMatter.Namespaces);
        Assert.False(sut.HasChanges);
    }
}
