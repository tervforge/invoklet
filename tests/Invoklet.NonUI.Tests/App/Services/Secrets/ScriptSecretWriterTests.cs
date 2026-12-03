using Invoklet.Contracts;
using Invoklet.NonUI.Tests.App.Services.Secrets.Fixtures;
using Invoklet.Secrets;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services.Secrets;

public sealed class ScriptSecretWriterTests
{
    [Fact]
    public async Task SaveAsync_AnotherWriterCreatesTheSecret_RequiresReplacementApproval()
    {
        // Arrange
        var fixture = new ScriptSecretWriterFixture();
        fixture.ArrangeConflict();
        var sut = fixture.CreateSut();

        // Act
        var saved = await sut.SaveAsync(fixture.Request, fixture.Value, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(saved);
        fixture.Authorize.Verify(ask => ask(fixture.ReplacementRequest, It.IsAny<CancellationToken>()), Times.Once);
        fixture.Store.Verify(store => store.Save(It.IsAny<IReadOnlyList<Secret>>(), "changed"), Times.Never);
        fixture.Created.Verify(record => record(It.IsAny<SecretAccess>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_AuthorizedCreation_RecordsTheGrant()
    {
        // Arrange
        var fixture = new ScriptSecretWriterFixture();
        fixture.ArrangeCreation();
        var sut = fixture.CreateSut();

        // Act
        var saved = await sut.SaveAsync(fixture.Request, fixture.Value, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(saved);
        fixture.Store.Verify(store => store.Save(
            It.Is<IReadOnlyList<Secret>>(secrets => secrets.Any(secret => secret.Name == fixture.Request.Name && secret.Value == fixture.Value)),
            "original"), Times.Once);
        fixture.Created.Verify(record => record(fixture.Request), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_TheUserAnswersAMissingSecretPrompt_DoesNotGrantWriteAccess()
    {
        // Arrange
        var fixture = new ScriptSecretWriterFixture();
        fixture.ArrangeInput();
        var sut = fixture.CreateSut();

        // Act
        var saved = await sut.SaveAsync(fixture.InputRequest, fixture.Value, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(saved);
        fixture.Store.Verify(store => store.Save(It.IsAny<IReadOnlyList<Secret>>(), "original"), Times.Once);
        fixture.Created.Verify(record => record(It.IsAny<SecretAccess>()), Times.Never);
    }
}
