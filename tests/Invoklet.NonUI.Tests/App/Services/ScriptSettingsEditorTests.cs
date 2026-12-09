using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;
using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class ScriptSettingsEditorTests
{
    [Fact]
    public void ChangeKind_AnotherKind_WritesItRewritesTheCodeAndCommits()
    {
        // Arrange
        var fixture = new ScriptSettingsEditorFixture();
        var calls = fixture.RecordCalls();
        var sut = fixture.CreateSut();

        // Act
        sut.ChangeKind(nameof(MdRunKind.Program));

        // Assert
        Assert.Equal(MdRunKind.Program, fixture.Settings.Kind);
        Assert.Equal(["template", "kind", "info", "reanalyze", "commit"], calls);
    }

    [Theory]
    [InlineData(nameof(MdRunKind.Statements))]
    [InlineData("NotAKind")]
    [InlineData(null)]
    public void ChangeKind_TheSameOrNoKind_ChangesNothing(string? kind)
    {
        // Arrange
        var fixture = new ScriptSettingsEditorFixture();
        var sut = fixture.CreateSut();

        // Act
        sut.ChangeKind(kind);

        // Assert
        Assert.Equal(MdRunKind.Statements, fixture.Settings.Kind);
        fixture.View.Verify(view => view.Commit(), Times.Never);
    }

    [Fact]
    public void ChangeKind_NoDocument_ChangesNothing()
    {
        // Arrange
        var fixture = new ScriptSettingsEditorFixture();
        fixture.View.SetupGet(view => view.FrontMatter).Returns((MdRunFrontMatter?)null);
        var sut = fixture.CreateSut();

        // Act
        sut.ChangeKind(nameof(MdRunKind.Program));

        // Assert
        fixture.View.Verify(view => view.Commit(), Times.Never);
    }

    [Fact]
    public void ChangeSdk_AVersion_WritesItAndCommits()
    {
        // Arrange
        var fixture = new ScriptSettingsEditorFixture();
        var calls = fixture.RecordCalls();
        var sut = fixture.CreateSut();

        // Act
        sut.ChangeSdk(ScriptSettingsEditorFixture.Net8);

        // Assert
        Assert.Equal("net8.0", fixture.Settings.TargetSdk.ToString());
        Assert.Equal(["info", "commit"], calls);
    }

    [Fact]
    public void ChangeSdk_TheLatestEntryWhileTheScriptSaysLatest_ChangesNothing()
    {
        // Arrange
        var fixture = new ScriptSettingsEditorFixture();
        var sut = fixture.CreateSut();

        // Act
        sut.ChangeSdk(ScriptSettingsEditorFixture.Latest);

        // Assert
        Assert.Equal(TargetSdk.Default, fixture.Settings.TargetSdk);
        fixture.View.Verify(view => view.Commit(), Times.Never);
    }

    [Theory]
    [InlineData("Staging", "Staging")]
    [InlineData("Defaults", null)]
    public void ChangeArgumentSet_AChoice_SelectsItsSet(string choice, string? expected)
    {
        // Arrange
        var fixture = new ScriptSettingsEditorFixture();
        fixture.Settings.SelectedArgumentSet = expected is null ? "Staging" : null;
        var calls = fixture.RecordCalls();
        var sut = fixture.CreateSut();

        // Act
        sut.ChangeArgumentSet(choice);

        // Assert
        Assert.Equal(expected, fixture.Settings.SelectedArgumentSet);
        Assert.Equal(["arguments", "commit"], calls);
    }

    [Fact]
    public void ChangeArgumentSet_TheSelectedSet_ChangesNothing()
    {
        // Arrange
        var fixture = new ScriptSettingsEditorFixture();
        var sut = fixture.CreateSut();

        // Act
        sut.ChangeArgumentSet("Defaults");

        // Assert
        fixture.View.Verify(view => view.Commit(), Times.Never);
    }

    [Fact]
    public void AddUsings_NewNamespaces_AddsThemAndCommits()
    {
        // Arrange
        var fixture = new ScriptSettingsEditorFixture();
        var calls = fixture.RecordCalls();
        var sut = fixture.CreateSut();

        // Act
        sut.AddUsings(["System.Text.Json"]);

        // Assert
        Assert.Contains("System.Text.Json", fixture.Settings.Namespaces!);
        Assert.Equal(["usings", "reanalyze", "commit"], calls);
    }

    [Fact]
    public void AddUsings_AlreadyThere_ChangesNothing()
    {
        // Arrange
        var fixture = new ScriptSettingsEditorFixture();
        fixture.Settings.Namespaces = ["System.Text.Json"];
        var sut = fixture.CreateSut();

        // Act
        sut.AddUsings(["System.Text.Json"]);

        // Assert
        fixture.View.Verify(view => view.Commit(), Times.Never);
    }
}
