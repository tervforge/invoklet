using Invoklet.Format.MdRun;
using Moq;

namespace Invoklet.NonUI.Tests.Contracts.Connections.Fixtures;

internal sealed class ConnectionPlaceholderResolverFixture
{
    public Mock<Func<string, string?>> Secret { get; } = new(MockBehavior.Strict);
    public Mock<Func<string, string?>> Environment { get; } = new(MockBehavior.Strict);
    public Mock<Func<string, CancellationToken, Task<bool>>> Authorize { get; } = new(MockBehavior.Strict);

    public IReadOnlyDictionary<string, MdRunValue> CreateParameters() => new Dictionary<string, MdRunValue>
    {
        ["nested"] = MdRunValue.List([MdRunValue.Of("prefix ${secret:example}"), MdRunValue.Of("${env:TEST_VARIABLE}")]),
    };

    public void ArrangeDenied() => Authorize.Setup(ask => ask("example", It.IsAny<CancellationToken>())).ReturnsAsync(false);
}
