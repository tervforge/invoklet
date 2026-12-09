using AvaloniaEdit.Document;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Format.MdRun;
using Invoklet.UserControls;

namespace Invoklet.Services;

/// <summary>The editor a tab renames a symbol in.</summary>
internal interface ISymbolRenameView
{
    /// <summary>The tab was closed: nothing more is renamed.</summary>
    bool IsClosed { get; }

    TextDocument Document { get; }

    /// <summary>The .inv document of the script; a reload can replace it while the text stays.</summary>
    MdRunDocument? Script { get; }

    int CaretOffset { get; }

    /// <summary>The new name the user typed, or null when the dialog was cancelled or cannot be shown.</summary>
    Task<string?> AskNewNameAsync(string currentName);

    void ShowStatus(string text, string colorKey);

    void FocusEditor();
}

/// <summary>
/// Rename (F2) of the symbol at the caret: every occurrence is replaced in one undo step, unless the new name clashes
/// with another symbol. Should the script change while the language service or the user is being asked, the rename is
/// cancelled rather than applied to offsets that no longer match.
/// </summary>
internal sealed class SymbolRename(ISymbolRenameView view, IIntelliSenseService intelliSense)
{
    public async Task RenameAsync()
    {
        var document = view.Document;
        var version = document.Version;
        var script = view.Script;
        var code = document.Text;
        var caretOffset = view.CaretOffset;
        var info = await intelliSense.GetRenameInfoAsync(code, caretOffset, CancellationToken.None);
        if (!IsCurrent()) return;
        if (info is null || info.Spans.Count == 0) return; // nothing renameable at the caret

        var newName = await view.AskNewNameAsync(info.CurrentName);
        if (string.IsNullOrEmpty(newName) || newName == info.CurrentName) return;
        if (!IsCurrent()) return;

        var conflict = await intelliSense.CheckRenameAsync(code, caretOffset, newName, CancellationToken.None);
        if (!IsCurrent()) return;
        if (conflict is not null)
        {
            view.ShowStatus(conflict, "Invoklet.Status.ErrorBrush");
            view.FocusEditor();
            return;
        }

        EditorNavigationMenus.ApplyRenameEdits(document, info.Spans, newName);
        view.FocusEditor();

        bool IsCurrent()
        {
            if (view.IsClosed) return false;
            // Reload can edit the document in place or replace only the script header.
            if (ReferenceEquals(view.Document, document) && ReferenceEquals(document.Version, version)
                && ReferenceEquals(view.Script, script)) return true;

            view.ShowStatus("Rename cancelled because the script changed. Try again.", "Invoklet.Status.CancelledBrush");
            return false;
        }
    }
}
