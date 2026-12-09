using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class ScriptInputPromptTests
{
    [Theory]
    [InlineData("Name?", "Name?")]
    [InlineData(null, "Input:")]
    [InlineData("", "Input:")]
    public void Show_APrompt_ShowsItsLabel(string? prompt, string expected)
    {
        // Arrange
        var fixture = new ScriptInputPromptFixture();
        var sut = fixture.CreateSut();

        // Act
        sut.Show(prompt, isPassword: true);

        // Assert
        fixture.View.Verify(view => view.ShowPrompt(expected, true), Times.Once);
    }

    [Fact]
    public void Show_TheTabIsClosed_ShowsNothing()
    {
        // Arrange
        var fixture = new ScriptInputPromptFixture();
        fixture.View.SetupGet(view => view.IsClosed).Returns(true);
        var sut = fixture.CreateSut();

        // Act
        sut.Show("Name?", isPassword: false);

        // Assert
        fixture.View.Verify(view => view.ShowPrompt(It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task SubmitAsync_ACurrentPrompt_HidesItSendsTheTextAndEchoesIt()
    {
        // Arrange
        var fixture = new ScriptInputPromptFixture();
        fixture.Run.Begin();
        var sut = fixture.CreateSut();
        sut.Show("Name?", isPassword: false);
        fixture.Typed("Ada");

        // Act
        await sut.SubmitAsync();

        // Assert
        fixture.View.Verify(view => view.HidePrompt(), Times.Once);
        fixture.Host.Verify(host => host.SendInputAsync("Ada", fixture.RunCts.Token), Times.Once);
        fixture.View.Verify(view => view.EchoInput("Ada"), Times.Once);
    }

    [Fact]
    public async Task SubmitAsync_APassword_SendsItWithoutEchoingIt()
    {
        // Arrange
        var fixture = new ScriptInputPromptFixture();
        var sut = fixture.CreateSut();
        sut.Show("Password?", isPassword: true);
        fixture.Typed("secret", masked: true);

        // Act
        await sut.SubmitAsync();

        // Assert
        fixture.Host.Verify(host => host.SendInputAsync("secret", It.IsAny<CancellationToken>()), Times.Once);
        fixture.View.Verify(view => view.EchoInput(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SubmitAsync_APromptOfAnEarlierRun_SendsNothing()
    {
        // Arrange
        var fixture = new ScriptInputPromptFixture();
        var sut = fixture.CreateSut();
        sut.Show("Name?", isPassword: false);
        fixture.Run.Begin();
        fixture.Typed("Ada");

        // Act
        await sut.SubmitAsync();

        // Assert
        fixture.Host.Verify(host => host.SendInputAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SubmitAsync_NoPromptShown_SendsNothing()
    {
        // Arrange
        var fixture = new ScriptInputPromptFixture();
        var sut = fixture.CreateSut();

        // Act
        await sut.SubmitAsync();

        // Assert
        fixture.Host.Verify(host => host.SendInputAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SubmitAsync_TheRunStopsWhileSending_DoesNotEcho()
    {
        // Arrange
        var fixture = new ScriptInputPromptFixture();
        fixture.Host.Setup(host => host.SendInputAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(fixture.RunCts.Cancel).Returns(Task.CompletedTask);
        var sut = fixture.CreateSut();
        sut.Show("Name?", isPassword: false);
        fixture.Typed("Ada");

        // Act
        await sut.SubmitAsync();

        // Assert
        fixture.View.Verify(view => view.EchoInput(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SubmitAsync_TheSendFails_ReportsItWithoutTheText()
    {
        // Arrange
        var fixture = new ScriptInputPromptFixture();
        fixture.Host.Setup(host => host.SendInputAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("Pipe broken while writing secret"));
        var sut = fixture.CreateSut();
        sut.Show("Password?", isPassword: true);
        fixture.Typed("secret", masked: true);

        // Act
        await sut.SubmitAsync();

        // Assert
        fixture.View.Verify(view => view.ShowError(It.Is<IOException>(error =>
            error.Message == "Could not send input to the script. Stop and run it again.")), Times.Once);
    }
}
