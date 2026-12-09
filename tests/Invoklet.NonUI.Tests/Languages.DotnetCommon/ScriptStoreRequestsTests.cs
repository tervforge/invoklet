using Invoklet.Contracts;
using Invoklet.Languages.DotnetCommon;
using Invoklet.NonUI.Tests.Languages.DotnetCommon.Fixtures;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.Languages.DotnetCommon;

[Trait("Platform", "Independent")]
public sealed class ScriptStoreRequestsTests
{
    private static ScriptInputRequest GetSecret(string name) => new(null, false, name, null, false, true, null);
    private static ScriptInputRequest SetSecret(string name, string value) => new(null, false, name, value, false, false, null);
    private static ScriptInputRequest GetPath(string name) => new(null, false, null, null, false, true, name);
    private static ScriptInputRequest ReadLine(string? secret = null) => new("Key?", true, secret, null, false, false, null);

    [Fact]
    public async Task TryAnswer_AStoredSecret_SendsIt()
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        fixture.Host.SetupGet(host => host.SecretReader).Returns(name => name == "api" ? "s3cret" : null);
        var sut = fixture.CreateSut();

        // Act
        var answered = sut.TryAnswer(GetSecret("api"), out var answering);
        await answering;

        // Assert
        Assert.True(answered);
        Assert.Equal("1" + ScriptStoreRequestsFixture.Base64("s3cret") + "\n", fixture.Answer);
    }

    [Fact]
    public async Task TryAnswer_ASecretTheUserDenies_SendsDeniedWithoutReadingIt()
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        var reader = new Mock<Func<string, string?>>();
        fixture.Host.SetupGet(host => host.SecretReader).Returns(reader.Object);
        fixture.Host.SetupGet(host => host.SecretAccessApprover).Returns((_, _) => Task.FromResult(false));
        var sut = fixture.CreateSut();

        // Act
        sut.TryAnswer(GetSecret("api"), out var answering);
        await answering;

        // Assert
        Assert.Equal("3\n", fixture.Answer);
        reader.Verify(read => read(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task TryAnswer_TheSecretStoreFails_SendsWhy()
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        fixture.Host.SetupGet(host => host.SecretReader).Returns(_ => throw new IOException("locked"));
        var sut = fixture.CreateSut();

        // Act
        sut.TryAnswer(GetSecret("api"), out var answering);
        await answering;

        // Assert
        Assert.Equal("2" + ScriptStoreRequestsFixture.Base64("Invoklet's Secret Store can't be read: locked") + "\n", fixture.Answer);
    }

    [Theory]
    [InlineData(true, "1\n")]
    [InlineData(false, "3\n")]
    public async Task TryAnswer_SetSecret_SendsWhetherItWasKept(bool kept, string expected)
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        fixture.Host.SetupGet(host => host.ScriptSecretSaver).Returns((_, _, _) => Task.FromResult(kept));
        var sut = fixture.CreateSut();

        // Act
        sut.TryAnswer(SetSecret("api", "v"), out var answering);
        await answering;

        // Assert
        Assert.Equal(expected, fixture.Answer);
    }

    [Fact]
    public async Task TryAnswer_SetSecretWithNoStore_SendsUnavailable()
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        var sut = fixture.CreateSut();

        // Act
        sut.TryAnswer(SetSecret("api", "v"), out var answering);
        await answering;

        // Assert
        Assert.Equal("0\n", fixture.Answer);
    }

    [Fact]
    public async Task TryAnswer_AStoredPath_SendsIt()
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        fixture.Host.SetupGet(host => host.PathReader).Returns(_ => "/data/in");
        var sut = fixture.CreateSut();

        // Act
        sut.TryAnswer(GetPath("data"), out var answering);
        await answering;

        // Assert
        Assert.Equal("1" + ScriptStoreRequestsFixture.Base64("/data/in") + "\n", fixture.Answer);
    }

    [Fact]
    public async Task TryAnswer_AnInvalidPathName_SendsWhy()
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        var sut = fixture.CreateSut();

        // Act
        sut.TryAnswer(GetPath(""), out var answering);
        await answering;

        // Assert
        Assert.StartsWith("4", fixture.Answer);
    }

    [Fact]
    public void TryAnswer_AReadLine_LeavesItToTheUser()
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        var sut = fixture.CreateSut();

        // Act
        var answered = sut.TryAnswer(ReadLine(), out _);

        // Assert
        Assert.False(answered);
        Assert.Equal("", fixture.Answer);
    }

    [Fact]
    public async Task KeepAnswerAsync_TheAnswerToAMissingSecret_KeepsIt()
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        var saver = new Mock<Func<SecretAccess, string?, CancellationToken, Task<bool>>>();
        saver.Setup(save => save(It.IsAny<SecretAccess>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        fixture.Host.SetupGet(host => host.ScriptSecretSaver).Returns(saver.Object);
        var sut = fixture.CreateSut();
        sut.TryAnswer(ReadLine(secret: "api"), out _);

        // Act
        await sut.KeepAnswerAsync("s3cret", CancellationToken.None);

        // Assert
        saver.Verify(save => save(It.Is<SecretAccess>(access => access.Name == "api" && !access.IsSave), "s3cret",
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(null, "s3cret")]
    [InlineData("api", "")]
    public async Task KeepAnswerAsync_NoSecretOrAnEmptyAnswer_KeepsNothing(string? secret, string answer)
    {
        // Arrange
        var fixture = new ScriptStoreRequestsFixture();
        var saver = new Mock<Func<SecretAccess, string?, CancellationToken, Task<bool>>>();
        fixture.Host.SetupGet(host => host.ScriptSecretSaver).Returns(saver.Object);
        var sut = fixture.CreateSut();
        sut.TryAnswer(ReadLine(secret), out _);

        // Act
        await sut.KeepAnswerAsync(answer, CancellationToken.None);

        // Assert
        saver.Verify(save => save(It.IsAny<SecretAccess>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
