using AvaloniaEdit.Document;
using Invoklet.Avalonia.CodeTextEditor;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Format.MdRun;

namespace Invoklet.Services;

/// <summary>The editor a tab applies code fixes to.</summary>
internal interface IEditorCodeFixView
{
    /// <summary>The tab was closed: nothing more is applied.</summary>
    bool IsClosed { get; }

    TextDocument Document { get; }

    /// <summary>The .inv document of the script, whose front matter holds its namespaces; null for a plain script.</summary>
    MdRunDocument? Script { get; }

    /// <summary>Runs <paramref name="action"/> on the UI thread: the language service answers on its own threads.</summary>
    Task OnUiThreadAsync(Action action);

    /// <summary>Adds the namespaces to the script's front matter.</summary>
    void AddUsings(IReadOnlyList<string> usings);

    void ShowStatus(string text, string colorKey);
}

/// <summary>
/// Applies the lightbulb's fixes, Fix All and "resolve all missing usings" to a tab's code. The language service works
/// out the new code from the code as it was asked; if the code or the service's context changed meanwhile, the answer
/// is dropped and the tab says so rather than overwriting the newer text.
/// </summary>
internal sealed class EditorCodeFixes(IEditorCodeFixView view, IIntelliSenseService intelliSense)
{
    // A null answer means the fix's key no longer resolves: the code or its context changed, or a newer analysis
    // replaced the key.
    public async Task ApplyAsync(CodeFixEntry fix)
    {
        var code = view.Document.Text;
        var contextVersion = intelliSense.ContextVersion;
        var materialized = await intelliSense.MaterializeFixAsync(code, fix.Key, CancellationToken.None);

        await view.OnUiThreadAsync(() =>
        {
            if (view.IsClosed) return;
            var stale = intelliSense.ContextVersion != contextVersion || view.Document.Text != code;
            Apply("Code fix", stale, materialized, view.Document, view.Script is not null);
        });
    }

    public async Task ApplyAllAsync(CodeFixEntry fix, CodeFixAllScope scope)
    {
        var document = view.Document;
        var version = document.Version;
        var script = view.Script;
        var contextVersion = intelliSense.ContextVersion;
        var materialized = await intelliSense.MaterializeFixAllAsync(document.Text, fix.Key, CodeFixApplication.ToContract(scope),
            CancellationToken.None);

        await view.OnUiThreadAsync(() =>
        {
            if (view.IsClosed) return;
            var stale = !ReferenceEquals(view.Document, document) || !ReferenceEquals(document.Version, version)
                        || !ReferenceEquals(view.Script, script) || intelliSense.ContextVersion != contextVersion;
            Apply("Fix All", stale, materialized, document, script is not null);
        });
    }

    /// <summary>
    /// Every unambiguous missing using of the code at once, the way a single fix adds its usings: into the front matter
    /// of a .inv script, as <c>using</c> lines on top of a plain one.
    /// </summary>
    public async Task ResolveAllUsingsAsync()
    {
        var code = view.Document.Text;
        var resolved = await intelliSense.ResolveAllMissingUsingsAsync(code);
        if (resolved.UsingsToAdd.Count == 0) return;

        await view.OnUiThreadAsync(() =>
        {
            if (view.IsClosed || view.Document.Text != code) return;
            if (view.Script is not null) view.AddUsings(resolved.UsingsToAdd);
            else view.Document.Text = CodeFixApplication.PrependUsings(resolved.UsingsToAdd, code);
        });
    }

    private void Apply(string action, bool stale, IMaterializedFix? materialized, TextDocument document, bool hasProjectFile)
    {
        if (CodeFixApplication.Refusal(action, stale, materialized) is { } refusal)
        {
            view.ShowStatus(refusal.Status, refusal.Cancelled ? "Invoklet.Status.CancelledBrush" : "Invoklet.Status.ErrorBrush");
            return;
        }

        var newCode = CodeFixApplication.NewCode(materialized!, hasProjectFile);
        if (document.Text != newCode) document.Text = newCode;
        if (hasProjectFile && materialized!.UsingsToAdd.Count > 0) view.AddUsings(materialized.UsingsToAdd);
    }
}
