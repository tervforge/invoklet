using Invoklet.Avalonia.CodeTextEditor;
using Invoklet.Contracts.IntelliSense;
using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class EditorCodeFixesTests
{
    private static readonly CodeFixEntry Entry = new(1, "Add using", CodeFixSeverity.Error, "fix-1");

    [Fact]
    public async Task ApplyAsync_AScriptWithFrontMatter_WritesTheCodeAndAddsTheUsingsToIt()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.HasFrontMatter();
        fixture.IntelliSense.Setup(item => item.MaterializeFixAsync(EditorCodeFixesFixture.Code, "fix-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(EditorCodeFixesFixture.Fix("var y = 1;", "System.Text"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ApplyAsync(Entry);

        // Assert
        Assert.Equal("var y = 1;", fixture.Document.Text);
        fixture.View.Verify(view => view.AddUsings(new[] { "System.Text" }), Times.Once);
    }

    [Fact]
    public async Task ApplyAsync_APlainScript_PutsTheUsingsIntoTheCode()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.IntelliSense.Setup(item => item.MaterializeFixAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EditorCodeFixesFixture.Fix("var y = 1;", "System.Text"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ApplyAsync(Entry);

        // Assert
        Assert.Equal("using System.Text;\nvar y = 1;", fixture.Document.Text);
        fixture.View.Verify(view => view.AddUsings(It.IsAny<IReadOnlyList<string>>()), Times.Never);
    }

    [Fact]
    public async Task ApplyAsync_AFixThatNamedSomething_StartsRenamingItWhereItLandedInThePlainScript()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.IntelliSense.Setup(item => item.MaterializeFixAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EditorCodeFixesFixture.FixNaming("var v = 1;", 4, "System.Text"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ApplyAsync(Entry);

        // Assert
        var offset = fixture.Document.Text.IndexOf("v =", StringComparison.Ordinal);
        fixture.View.Verify(view => view.RenameAt(offset), Times.Once);
    }

    [Fact]
    public async Task ApplyAsync_AFixThatNamedNothing_DoesNotStartARename()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.IntelliSense.Setup(item => item.MaterializeFixAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EditorCodeFixesFixture.Fix("var y = 1;"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ApplyAsync(Entry);

        // Assert
        fixture.View.Verify(view => view.RenameAt(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task ApplyAsync_TheCodeChangedMeanwhile_KeepsTheNewCodeAndSaysTheFixWasCancelled()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.IntelliSense.Setup(item => item.MaterializeFixAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => fixture.Document.Text = "var typed = 2;")
            .ReturnsAsync(EditorCodeFixesFixture.Fix("var y = 1;"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ApplyAsync(Entry);

        // Assert
        Assert.Equal("var typed = 2;", fixture.Document.Text);
        fixture.View.Verify(view => view.ShowStatus(It.IsAny<string>(), "Invoklet.Status.CancelledBrush"), Times.Once);
    }

    [Fact]
    public async Task ApplyAsync_TheKeyNoLongerResolves_SaysTheFixCouldNotBeApplied()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.IntelliSense.Setup(item => item.MaterializeFixAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IMaterializedFix?)null);
        var sut = fixture.CreateSut();

        // Act
        await sut.ApplyAsync(Entry);

        // Assert
        Assert.Equal(EditorCodeFixesFixture.Code, fixture.Document.Text);
        fixture.View.Verify(view => view.ShowStatus(It.IsAny<string>(), "Invoklet.Status.ErrorBrush"), Times.Once);
    }

    [Fact]
    public async Task ApplyAsync_TheTabClosedMeanwhile_AppliesNothing()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.View.SetupGet(view => view.IsClosed).Returns(true);
        fixture.IntelliSense.Setup(item => item.MaterializeFixAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EditorCodeFixesFixture.Fix("var y = 1;"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ApplyAsync(Entry);

        // Assert
        Assert.Equal(EditorCodeFixesFixture.Code, fixture.Document.Text);
    }

    [Fact]
    public async Task ApplyAllAsync_Unchanged_WritesTheFixForTheScope()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.IntelliSense.Setup(item => item.MaterializeFixAllAsync(EditorCodeFixesFixture.Code, "fix-1", FixAllScope.Document,
            It.IsAny<CancellationToken>())).ReturnsAsync(EditorCodeFixesFixture.Fix("var y = 1;"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ApplyAllAsync(Entry, CodeFixAllScope.Document);

        // Assert
        Assert.Equal("var y = 1;", fixture.Document.Text);
    }

    [Fact]
    public async Task ApplyAllAsync_TheContextChangedMeanwhile_KeepsTheCode()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.IntelliSense.SetupSequence(item => item.ContextVersion).Returns(1).Returns(2);
        fixture.IntelliSense.Setup(item => item.MaterializeFixAllAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<FixAllScope>(),
            It.IsAny<CancellationToken>())).ReturnsAsync(EditorCodeFixesFixture.Fix("var y = 1;"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ApplyAllAsync(Entry, CodeFixAllScope.Document);

        // Assert
        Assert.Equal(EditorCodeFixesFixture.Code, fixture.Document.Text);
        fixture.View.Verify(view => view.ShowStatus(It.IsAny<string>(), "Invoklet.Status.CancelledBrush"), Times.Once);
    }

    [Fact]
    public async Task ResolveAllUsingsAsync_AScriptWithFrontMatter_AddsThemToIt()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.HasFrontMatter();
        fixture.IntelliSense.Setup(item => item.ResolveAllMissingUsingsAsync(EditorCodeFixesFixture.Code, It.IsAny<CancellationToken>()))
            .ReturnsAsync(EditorCodeFixesFixture.Fix(EditorCodeFixesFixture.Code, "System.Linq"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ResolveAllUsingsAsync();

        // Assert
        fixture.View.Verify(view => view.AddUsings(new[] { "System.Linq" }), Times.Once);
        Assert.Equal(EditorCodeFixesFixture.Code, fixture.Document.Text);
    }

    [Fact]
    public async Task ResolveAllUsingsAsync_APlainScript_PrependsUsingLines()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.IntelliSense.Setup(item => item.ResolveAllMissingUsingsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EditorCodeFixesFixture.Fix(EditorCodeFixesFixture.Code, "System.Linq"));
        var sut = fixture.CreateSut();

        // Act
        await sut.ResolveAllUsingsAsync();

        // Assert
        Assert.Equal("using System.Linq;\n" + EditorCodeFixesFixture.Code, fixture.Document.Text);
    }

    [Fact]
    public async Task ResolveAllUsingsAsync_NothingResolved_ChangesNothing()
    {
        // Arrange
        var fixture = new EditorCodeFixesFixture();
        fixture.IntelliSense.Setup(item => item.ResolveAllMissingUsingsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(EditorCodeFixesFixture.Fix(EditorCodeFixesFixture.Code));
        var sut = fixture.CreateSut();

        // Act
        await sut.ResolveAllUsingsAsync();

        // Assert
        fixture.View.Verify(view => view.OnUiThreadAsync(It.IsAny<Action>()), Times.Never);
    }
}
