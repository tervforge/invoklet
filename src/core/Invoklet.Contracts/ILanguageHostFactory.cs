using Invoklet.Contracts.IntelliSense;
using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;

namespace Invoklet.Contracts;

// Marker interface — extend with language-specific settings.
public interface ILanguageHostOptions { }

// Shared default for every concrete ILanguageHostOptions' own OutputName property (the base name a
// language's compiler writes its throwaway source/project/binary under, inside a script's temp or
// persistent build-cache output directory) — a leftover generic identifier from the project's
// pre-Invoklet name, kept only as an internal build-artifact name (never shown to the user), not
// worth renaming and touching every persisted build-cache directory's on-disk file names. Was
// previously the same string literal duplicated independently across both language options classes
// and EditorTabItemControl's own sourceFilePath computation.
public static class LanguageHostOptionsDefaults
{
    public const string OutputName = "InvokletQuery";
}

// A language that runs its own code: the language and its platform in one object. Kept while
// languages move to ILanguage plus an IPlatform.
// Plugins compiled against Contracts 1.0 bind to the members declared here, so every member it had
// stays declared on it (the ILanguage ones as `new`, with the same defaults), and ILanguage reaches
// them through the explicit implementations below. See ILanguage for what each member means.
public interface ILanguageHostFactory : ILanguage
{
    new string Language { get; }

    new string DisplayName { get; }

    new LanguageHostCapabilities Capabilities { get; }

    new IReadOnlyDictionary<string, string> Snippets { get; }

    new EditorLanguageProfile EditorProfile { get; }

    new string? CodeForKind(string code, MdRunKind kind, string indent = "    ") => null;

    new IIntelliSenseService? CreateIntelliSense(CancellationToken cancellationToken) => null;

    new Task<IIntelliSenseService?> CreateIntelliSenseAsync(CancellationToken cancellationToken) =>
        Task.Run(() => CreateIntelliSense(cancellationToken), cancellationToken);

    new void WarmUpIntelliSense() { }

    string ILanguage.Language => Language;
    string ILanguage.DisplayName => DisplayName;
    string? ILanguage.PlatformId => null;
    LanguageHostCapabilities ILanguage.Capabilities => Capabilities;
    IReadOnlyDictionary<string, string> ILanguage.Snippets => Snippets;
    EditorLanguageProfile ILanguage.EditorProfile => EditorProfile;
    string? ILanguage.CodeForKind(string code, MdRunKind kind, string indent) => CodeForKind(code, kind, indent);
    IIntelliSenseService? ILanguage.CreateIntelliSense(CancellationToken cancellationToken) => CreateIntelliSense(cancellationToken);
    Task<IIntelliSenseService?> ILanguage.CreateIntelliSenseAsync(CancellationToken cancellationToken) =>
        CreateIntelliSenseAsync(cancellationToken);
    void ILanguage.WarmUpIntelliSense() => WarmUpIntelliSense();

    ILanguageHost Create(ILanguageHostOptions? options = null);

    // A host for what the run asks for (see ExecutionRequest): the language's backend builds its own
    // options from it — references, macros, package sources, its runtime library — so callers never do.
    ILanguageHost Create(ExecutionRequest request)
        => throw new NotSupportedException($"The {DisplayName} language does not run execution requests.");
}

/// <summary>A registered language as the app offers it.</summary>
/// <param name="Id">The registry key, also the <c>language:</c> value of a .inv file.</param>
/// <param name="DisplayName">The name shown for it, such as "Visual Basic".</param>
/// <param name="IconResourceKey">Its icon's resource key (see <see cref="EditorLanguageProfile"/>), or null.</param>
public sealed record LanguageDescriptor(
    string Id, string DisplayName, LanguageHostCapabilities Capabilities, string? IconResourceKey);

public interface ILanguageHostRegistry
{
    IReadOnlyList<string> SupportedLanguages { get; }

    // In registration order: the order the app lists them in.
    IReadOnlyList<LanguageDescriptor> Languages { get; }

    void Register(ILanguageHostFactory factory);

    // A language whose code its platform (ILanguage.PlatformId) runs.
    void Register(ILanguage language);

    // A platform adds no language of its own: it runs the code of the languages that name it.
    void Register(IPlatform platform);
    void Unregister(string language);
    bool IsRegistered(string language);

    LanguageHostCapabilities GetCapabilities(string language);
    IReadOnlyDictionary<string, string> GetSnippets(string language);
    EditorLanguageProfile GetEditorProfile(string language);
    string GetDisplayName(string language);
    string? GetCodeForKind(string language, string code, MdRunKind kind, string indent = "    ");

    // See ILanguage.CreateIntelliSenseAsync; null for a language that isn't registered.
    Task<IIntelliSenseService?> CreateIntelliSenseAsync(string language, CancellationToken cancellationToken);

    // Every registered language's ILanguage.WarmUpIntelliSense.
    void WarmUpIntelliSense();

    // Only for a language registered as an ILanguageHostFactory.
    ILanguageHost Create(string language, ILanguageHostOptions? options = null);

    // See ILanguageHostFactory.Create(ExecutionRequest) and IPlatform.Create.
    ILanguageHost Create(string language, ExecutionRequest request);
}
