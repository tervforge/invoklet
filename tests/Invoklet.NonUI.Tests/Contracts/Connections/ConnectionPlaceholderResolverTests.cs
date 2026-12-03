using Invoklet.Contracts.Connections;
using Invoklet.NonUI.Tests.Contracts.Connections.Fixtures;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.Contracts.Connections;

public sealed class ConnectionPlaceholderResolverTests
{
    [Fact]
    public async Task ResolveForScriptAsync_SecretAccessDenied_DoesNotLoadCredentials()
    {
        // Arrange
        var fixture = new ConnectionPlaceholderResolverFixture();
        fixture.ArrangeDenied();
        var parameters = fixture.CreateParameters();

        // Act
        var error = await Record.ExceptionAsync(() => ConnectionPlaceholderResolver.ResolveForScriptAsync(parameters,
            fixture.Secret.Object, fixture.Environment.Object, fixture.Authorize.Object, TestContext.Current.CancellationToken));

        // Assert
        Assert.IsType<UnauthorizedAccessException>(error);
        fixture.Authorize.Verify(ask => ask("example", It.IsAny<CancellationToken>()), Times.Once);
        fixture.Secret.Verify(read => read(It.IsAny<string>()), Times.Never);
        fixture.Environment.Verify(read => read(It.IsAny<string>()), Times.Never);
    }
}
