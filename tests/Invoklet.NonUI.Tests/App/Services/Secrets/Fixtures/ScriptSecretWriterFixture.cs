using Invoklet.Contracts;
using Invoklet.Secrets;
using Invoklet.Services.Secrets;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Secrets.Fixtures;

internal sealed class ScriptSecretWriterFixture
{
    private readonly Mock<ISecretStore> _store = new(MockBehavior.Strict);
    public Mock<Func<SecretAccess, CancellationToken, Task<bool>>> Authorize { get; } = new(MockBehavior.Strict);
    public Mock<Func<SecretAccess, Task>> Created { get; } = new(MockBehavior.Strict);

    public SecretAccess Request { get; } = new ScriptSecretContext(null).Request("example", isSave: true);
    public SecretAccess InputRequest => Request with { IsSave = false };
    public SecretAccess ReplacementRequest => Request with { Change = SecretChange.Replace };
    public string Value { get; } = "user value";

    public void ArrangeConflict()
    {
        _store.SetupSequence(store => store.LoadSnapshot())
            .Returns(new SecretStoreSnapshot([], "original"))
            .Returns(new SecretStoreSnapshot([new Secret(Request.Name, "another value")], "changed"));
        _store.Setup(store => store.Save(It.IsAny<IReadOnlyList<Secret>>(), "original")).Throws<SecretStoreConflictException>();
        Authorize.Setup(ask => ask(Request, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        Authorize.Setup(ask => ask(ReplacementRequest, It.IsAny<CancellationToken>())).ReturnsAsync(false);
    }

    public void ArrangeCreation()
    {
        _store.Setup(store => store.LoadSnapshot()).Returns(new SecretStoreSnapshot([], "original"));
        _store.Setup(store => store.Save(It.IsAny<IReadOnlyList<Secret>>(), "original")).Returns("created");
        Authorize.Setup(ask => ask(Request, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        Created.Setup(record => record(Request)).Returns(Task.CompletedTask);
    }

    public void ArrangeInput()
    {
        _store.Setup(store => store.LoadSnapshot()).Returns(new SecretStoreSnapshot([], "original"));
        _store.Setup(store => store.Save(It.IsAny<IReadOnlyList<Secret>>(), "original")).Returns("created");
        Authorize.Setup(ask => ask(InputRequest, It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    public Mock<ISecretStore> Store => _store;

    public ScriptSecretWriter CreateSut() => new(_store.Object, Authorize.Object, Created.Object);
}
