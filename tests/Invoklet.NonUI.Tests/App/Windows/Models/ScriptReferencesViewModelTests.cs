using System.Windows.Input;
using Invoklet.NonUI.Tests.App.Windows.Models.Fixtures;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Windows.Models;

public sealed class ScriptReferencesViewModelTests
{
    [Fact]
    public void Add_PathWithAMacro_IsKeptAsEnteredAndCountsAsAnEdit()
    {
        // Arrange
        var fixture = new ScriptReferencesViewModelFixture();
        var frontMatter = ScriptReferencesViewModelFixture.CreateFrontMatter();
        using var sut = fixture.CreateSut(frontMatter);

        // Act
        var added = sut.Add("  $(MyDocuments)/My.dll ");

        // Assert
        Assert.True(added);
        Assert.Equal(["$(MyDocuments)/My.dll"], sut.Items.Select(i => i.Value));
        Assert.True(sut.HasChanges);
        Assert.Equal(1, fixture.Edits);
    }

    [Theory]
    [InlineData("", "Enter the path to a .dll.")]
    [InlineData("../App/App.csproj", "Project references aren't supported. Reference the project's built .dll instead.")]
    [InlineData("lib/My.dll", "\"lib/My.dll\" is already referenced.")]
    public void Add_InvalidReference_IsRejectedWithItsReason(string reference, string error)
    {
        // Arrange
        var fixture = new ScriptReferencesViewModelFixture();
        using var sut = fixture.CreateSut(ScriptReferencesViewModelFixture.CreateFrontMatter("lib/My.dll"));

        // Act
        var added = sut.Add(reference);

        // Assert
        Assert.False(added);
        Assert.Equal(error, sut.Error);
        Assert.Equal(["lib/My.dll"], sut.Items.Select(i => i.Value));
        Assert.Equal(0, fixture.Edits);
    }

    [Fact]
    public void Add_NoScriptOpen_AddsNothing()
    {
        // Arrange
        var fixture = new ScriptReferencesViewModelFixture();
        using var sut = fixture.CreateSut(null);

        // Act
        var added = sut.Add("lib/My.dll");

        // Assert
        Assert.False(added);
        Assert.Empty(sut.Items);
        Assert.False(sut.IsEnabled);
    }

    [Fact]
    public void AddCommand_ValidInput_AddsItAndClearsTheInput()
    {
        // Arrange
        var fixture = new ScriptReferencesViewModelFixture();
        using var sut = fixture.CreateSut(ScriptReferencesViewModelFixture.CreateFrontMatter());
        sut.NewReference = "lib/My.dll";

        // Act
        ((ICommand)sut.AddCommand).Execute(null);

        // Assert
        Assert.Equal("", sut.NewReference);
        Assert.Equal(["lib/My.dll"], sut.Items.Select(i => i.Value));
    }

    [Fact]
    public void ApplyTo_ReferenceRemoved_WritesTheRemainingReferences()
    {
        // Arrange
        var fixture = new ScriptReferencesViewModelFixture();
        var frontMatter = ScriptReferencesViewModelFixture.CreateFrontMatter("a.dll", "b.dll");
        using var sut = fixture.CreateSut(frontMatter);
        ((ICommand)sut.Items[0].RemoveCommand).Execute(null);

        // Act
        sut.ApplyTo(frontMatter);

        // Assert
        Assert.Equal(["b.dll"], frontMatter.References);
        Assert.False(sut.HasChanges);
        Assert.Equal(1, fixture.Edits);
    }
}
