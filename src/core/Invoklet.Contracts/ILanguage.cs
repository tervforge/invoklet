using Invoklet.Contracts.IntelliSense;
using Invoklet.Format.MdRun;

namespace Invoklet.Contracts;

// A language as the editor sees it: its name, editor conventions and intelligence. Running its code
// is up to the platform it names (see IPlatform), so a language whose platform is missing still opens
// and edits, and fails only when it runs.
public interface ILanguage
{
    string Language { get; }

    // Human-readable name for UI surfaces that list languages (e.g. the Preferences window's
    // Languages settings tree) — Language itself is the internal registry key
    // ("csharp"/"vb"), not something to show a user directly.
    string DisplayName { get; }

    // The id of the platform (IPlatform.Id) that runs this language's code, such as "dotnet"; null
    // for a language that runs its code itself (an ILanguageHostFactory).
    string? PlatformId { get; }

    LanguageHostCapabilities Capabilities { get; }

    // Tab-expandable editor snippets for this language: keyword → template with a `${0}` cursor
    // marker and optional `${1:default}` fields that Tab moves between (see
    // Invoklet.Avalonia.CodeTextEditor.CodeTextEditor.Snippets). Empty for languages with none defined yet.
    IReadOnlyDictionary<string, string> Snippets { get; }

    // Lexical/syntactic conventions for CodeTextEditor's triggers, brace pairs, and indentation —
    // see EditorLanguageProfile. Same reasoning as Snippets above.
    EditorLanguageProfile EditorProfile { get; }

    // The code a script gets when it switches to <kind> — for Program, a Main skeleton for empty code
    // or the existing statements wrapped in Main — with a `${0}` caret marker, as in Snippets. Null
    // when the code should stay as it is (it already fits the kind, or the language has no template).
    // <indent> is one level of the editor's indentation (a tab, or its width in spaces): the template's
    // own lines use it; the script's lines keep theirs.
    string? CodeForKind(string code, MdRunKind kind, string indent = "    ") => null;

    // Editor intelligence (completion, diagnostics, quick fixes...) for one open document, or null when
    // the language has none. Every call creates a new, stateful service that the caller owns and
    // disposes: one per tab, never shared. Creating it can take a while (it loads metadata), so callers
    // run it off the UI thread. A cancelled token may end it early with OperationCanceledException;
    // a service that is returned anyway still belongs to the caller.
    IIntelliSenseService? CreateIntelliSense(CancellationToken cancellationToken) => null;

    // CreateIntelliSense off the caller's thread, which is the UI thread. A language whose start-up can wait without holding a thread
    // replaces this; it must not block its caller either.
    Task<IIntelliSenseService?> CreateIntelliSenseAsync(CancellationToken cancellationToken) =>
        Task.Run(() => CreateIntelliSense(cancellationToken), cancellationToken);

    // Prepares what every CreateIntelliSense call shares, so the first document opens fast. Off the UI thread.
    void WarmUpIntelliSense() { }
}
