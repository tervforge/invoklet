using Invoklet.Contracts;
using Invoklet.NonUI.Tests.Contracts.Fixtures;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.Contracts;

[Trait("Platform", "Independent")]
public class LanguageHostRegistryTests
{
    private static ILanguageHostFactory Language(string id) => new FactoryOnly(id);

    // Implements only the members ILanguageHostFactory declares, explicitly, as a plugin compiled against the first contracts does.
    private sealed class FactoryOnly(string id) : ILanguageHostFactory
    {
        string ILanguageHostFactory.Language => id;
        string ILanguageHostFactory.DisplayName => id;
        LanguageHostCapabilities ILanguageHostFactory.Capabilities => default;
        IReadOnlyDictionary<string, string> ILanguageHostFactory.Snippets { get; } = new Dictionary<string, string> { ["kw"] = "${0}" };
        EditorLanguageProfile ILanguageHostFactory.EditorProfile { get; } = new() { LineCommentPrefix = "--" };
        string? ILanguageHostFactory.CodeForKind(string code, Invoklet.Format.MdRun.MdRunKind kind, string indent) => "code";
        ILanguageHost ILanguageHostFactory.Create(ILanguageHostOptions? options) => throw new NotSupportedException();
    }

    [Fact]
    public void ILanguage_Should_ReachTheMembersAFactoryImplementsOnILanguageHostFactory()
    {
        ILanguage language = Language("lua");

        Assert.Equal("lua", language.Language);
        Assert.Equal("lua", language.DisplayName);
        Assert.Null(language.PlatformId);
        Assert.Equal("${0}", language.Snippets["kw"]);
        Assert.Equal("--", language.EditorProfile.LineCommentPrefix);
        Assert.Equal("code", language.CodeForKind("", default));
        Assert.Null(language.CreateIntelliSense(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Register_Should_RefuseASecondLanguageOfAnId_LetterCaseAside()
    {
        var registry = new LanguageHostRegistry();
        var first = Language("csharp");
        registry.Register(first);

        var ex = Assert.Throws<InvalidOperationException>(() => registry.Register(Language("CSharp")));

        Assert.Contains("CSharp", ex.Message);
        Assert.Equal(["csharp"], registry.SupportedLanguages);
        Assert.Equal("csharp", registry.GetDisplayName("CSHARP"));
    }

    [Fact]
    public void Register_Should_AcceptALanguageAgain_AfterItWasUnregistered()
    {
        var registry = new LanguageHostRegistry();
        registry.Register(Language("csharp"));
        registry.Register(Language("vb"));
        registry.Unregister("csharp");

        registry.Register(Language("csharp"));

        Assert.Equal(["vb", "csharp"], registry.SupportedLanguages);
    }

    [Fact]
    public void Create_Should_BuildTheHostOnTheLanguagesPlatform_AndGiveItTheSecrets()
    {
        var fixture = new LanguageHostRegistryFixture();
        var registry = fixture.CreateSut();
        registry.Register(fixture.Platform.Object);
        registry.Register(fixture.Language.Object);

        var host = registry.Create(LanguageHostRegistryFixture.LanguageId, fixture.Request);

        Assert.Same(fixture.Host.Object, host);
        Assert.Same(fixture.SecretSaver, fixture.Host.Object.SecretSaver);
        Assert.Same(fixture.SecretReader, fixture.Host.Object.SecretReader);
        fixture.Platform.Verify(p => p.Create(fixture.Language.Object, fixture.Request), Times.Once);
    }

    [Fact]
    public void Create_Should_NameTheMissingPlatform_WhileTheLanguageStaysListed()
    {
        var fixture = new LanguageHostRegistryFixture();
        var registry = fixture.CreateSut();
        registry.Register(fixture.Language.Object);

        var ex = Assert.Throws<InvalidOperationException>(() => registry.Create(LanguageHostRegistryFixture.LanguageId, fixture.Request));

        Assert.Equal("Language 'lua' needs the 'luajit' platform, which is not installed or is disabled.", ex.Message);
        Assert.Equal([LanguageHostRegistryFixture.LanguageId], registry.SupportedLanguages);
        Assert.Equal("Lua", registry.GetDisplayName(LanguageHostRegistryFixture.LanguageId));
    }

    [Fact]
    public void Create_Should_RefuseHostOptions_ForALanguageItsPlatformRuns()
    {
        var fixture = new LanguageHostRegistryFixture();
        var registry = fixture.CreateSut();
        registry.Register(fixture.Platform.Object);
        registry.Register(fixture.Language.Object);

        Assert.Throws<NotSupportedException>(() => registry.Create(LanguageHostRegistryFixture.LanguageId, (ILanguageHostOptions?)null));
    }

    [Fact]
    public void Register_Should_AddNoLanguage_ForAPlatform()
    {
        var fixture = new LanguageHostRegistryFixture();
        var registry = fixture.CreateSut();

        registry.Register(fixture.Platform.Object);

        Assert.Empty(registry.SupportedLanguages);
        Assert.Empty(registry.Languages);
    }

    [Fact]
    public void Register_Should_RefuseASecondPlatformOfAnId_LetterCaseAside()
    {
        var fixture = new LanguageHostRegistryFixture();
        var registry = fixture.CreateSut();
        registry.Register(fixture.Platform.Object);

        var ex = Assert.Throws<InvalidOperationException>(() => registry.Register(fixture.OtherPlatform()));

        Assert.Contains("LUAJIT", ex.Message);
    }
}
