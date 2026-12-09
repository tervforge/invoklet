using Invoklet.Contracts.IntelliSense;
using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class SymbolRenameTests
{
    [Fact]
    public async Task RenameAsync_ANewName_ReplacesEveryOccurrence()
    {
        // Arrange
        var fixture = new SymbolRenameFixture();
        fixture.View.Setup(view => view.AskNewNameAsync("n")).ReturnsAsync("count");
        var sut = fixture.CreateSut();

        // Act
        await sut.RenameAsync();

        // Assert
        Assert.Equal("var count = 1; count++;", fixture.Document.Text);
        fixture.View.Verify(view => view.FocusEditor(), Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("n")]
    public async Task RenameAsync_CancelledOrTheSameName_ChangesNothing(string? newName)
    {
        // Arrange
        var fixture = new SymbolRenameFixture();
        fixture.View.Setup(view => view.AskNewNameAsync("n")).ReturnsAsync(newName);
        var sut = fixture.CreateSut();

        // Act
        await sut.RenameAsync();

        // Assert
        Assert.Equal(SymbolRenameFixture.Code, fixture.Document.Text);
        fixture.IntelliSense.Verify(item => item.CheckRenameAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RenameAsync_NothingRenameableAtTheCaret_AsksNothing()
    {
        // Arrange
        var fixture = new SymbolRenameFixture();
        fixture.IntelliSense.Setup(item => item.GetRenameInfoAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IRenameInfo?)null);
        var sut = fixture.CreateSut();

        // Act
        await sut.RenameAsync();

        // Assert
        fixture.View.Verify(view => view.AskNewNameAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RenameAsync_TheNameClashes_ShowsTheConflictAndChangesNothing()
    {
        // Arrange
        var fixture = new SymbolRenameFixture();
        fixture.View.Setup(view => view.AskNewNameAsync("n")).ReturnsAsync("x");
        fixture.IntelliSense.Setup(item => item.CheckRenameAsync(SymbolRenameFixture.Code, 4, "x", It.IsAny<CancellationToken>()))
            .ReturnsAsync("'x' is already defined.");
        var sut = fixture.CreateSut();

        // Act
        await sut.RenameAsync();

        // Assert
        Assert.Equal(SymbolRenameFixture.Code, fixture.Document.Text);
        fixture.View.Verify(view => view.ShowStatus("'x' is already defined.", "Invoklet.Status.ErrorBrush"), Times.Once);
    }

    [Fact]
    public async Task RenameAsync_TheScriptChangesWhileTheNameIsAsked_CancelsTheRename()
    {
        // Arrange
        var fixture = new SymbolRenameFixture();
        fixture.View.Setup(view => view.AskNewNameAsync("n")).Callback(() => fixture.Document.Insert(0, "// "))
            .ReturnsAsync("count");
        var sut = fixture.CreateSut();

        // Act
        await sut.RenameAsync();

        // Assert
        Assert.Equal("// " + SymbolRenameFixture.Code, fixture.Document.Text);
        fixture.View.Verify(view => view.ShowStatus(It.IsAny<string>(), "Invoklet.Status.CancelledBrush"), Times.Once);
    }

    [Fact]
    public async Task RenameAsync_TheTabClosedMeanwhile_ChangesNothing()
    {
        // Arrange
        var fixture = new SymbolRenameFixture();
        fixture.View.Setup(view => view.AskNewNameAsync("n")).Callback(() => fixture.View.SetupGet(view => view.IsClosed).Returns(true))
            .ReturnsAsync("count");
        var sut = fixture.CreateSut();

        // Act
        await sut.RenameAsync();

        // Assert
        Assert.Equal(SymbolRenameFixture.Code, fixture.Document.Text);
        fixture.View.Verify(view => view.ShowStatus(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
}
