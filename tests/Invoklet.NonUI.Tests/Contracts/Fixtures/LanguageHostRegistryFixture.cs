using Invoklet.Contracts;
using Invoklet.Contracts.Models;
using Moq;

namespace Invoklet.NonUI.Tests.Contracts.Fixtures;

public sealed class LanguageHostRegistryFixture
{
    public const string LanguageId = "lua";
    public const string PlatformId = "luajit";

    public Mock<ILanguage> Language { get; } = new();
    public Mock<IPlatform> Platform { get; } = new();
    public Mock<LanguageHostBase> Host { get; } = new();
    public ExecutionRequest Request { get; } = new();
    public Action<string, string?> SecretSaver { get; } = (_, _) => { };
    public Func<string, string?> SecretReader { get; } = _ => null;

    public LanguageHostRegistryFixture()
    {
        Language.SetupGet(l => l.Language).Returns(LanguageId);
        Language.SetupGet(l => l.DisplayName).Returns("Lua");
        Language.SetupGet(l => l.PlatformId).Returns(PlatformId);
        Platform.SetupGet(p => p.Id).Returns(PlatformId);
        Platform.Setup(p => p.Create(Language.Object, Request)).Returns(Host.Object);
    }

    public IPlatform OtherPlatform()
    {
        var platform = new Mock<IPlatform>();
        platform.SetupGet(p => p.Id).Returns(PlatformId.ToUpperInvariant());
        return platform.Object;
    }

    public LanguageHostRegistry CreateSut() => new() { SecretSaver = SecretSaver, SecretReader = SecretReader };
}
