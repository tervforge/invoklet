using Avalonia.Controls;
using AvaloniaEdit.Document;
using Invoklet.Avalonia.CodeTextEditor;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Services;

namespace Invoklet.UserControls;

// What the editor's symbol navigation shows: the rename edit, the Find References and Go to Implementation menus, and the
// editor as SymbolNavigator moves in it.
internal static class EditorNavigationMenus
{
    // Split out from ShowRenameSymbolAsync so the actual edit-application logic (order-of-operations
    // and undo-grouping, both easy to get subtly wrong) can be tested directly against a plain
    // TextDocument, without needing a real modal dialog in the loop.
    internal static void ApplyRenameEdits(TextDocument document, IReadOnlyList<IDocumentHighlightSpan> spans,
        string newName)
    {
        // Descending order so replacing one span never shifts the offsets of spans still to come —
        // Document.Replace is purely offset-based and doesn't adjust sibling calls for you.
        // RunUpdate groups the whole sequence into a single undo step (Ctrl+Z undoes the entire
        // rename, not one occurrence at a time).
        using (document.RunUpdate())
        {
            foreach (var span in spans.OrderByDescending(s => s.Start))
                document.Replace(span.Start, span.Length, newName);
        }
    }

    // Shift+F12 (CodeTextEditor.FindReferencesRequested): see SymbolNavigator.FindReferencesAsync.
    // Built apart from opening it so tests can inspect the built menu's items/click-wiring directly, since headless Avalonia has no reliable
    // way to drive an actual popup open/click interaction.
    internal static ContextMenu? BuildFindReferencesMenu(
        IReadOnlyList<IDocumentHighlightSpan> highlights, CodeTextEditor editor)
    {
        if (highlights.Count == 0) return null;

        var menu = new ContextMenu();
        foreach (var span in highlights.OrderBy(h => h.Start))
        {
            var line = editor.Document.GetLineByOffset(span.Start);
            var lineText = editor.Document.GetText(line).Trim();
            var header = new TextBlock { Text = $"Line {line.LineNumber}: {lineText}" };

            var item = new MenuItem { Header = header };
            item.Click += (_, _) => JumpTo(editor, span.Start);
            menu.Items.Add(item);
        }

        return menu;
    }

    // internal (not private): same rationale as BuildFindReferencesMenu — lets tests inspect the
    // built menu's items/click-wiring directly, since headless Avalonia has no reliable way to drive
    // an actual popup open/click interaction.
    internal static ContextMenu? BuildGoToImplementationMenu(
        IReadOnlyList<IImplementationLocation> implementations, CodeTextEditor editor)
    {
        if (implementations.Count == 0) return null;

        var menu = new ContextMenu();
        foreach (var impl in implementations.OrderBy(i => i.Offset))
        {
            var item = new MenuItem { Header = impl.DisplayName };
            item.Click += (_, _) => JumpTo(editor, impl.Offset);
            menu.Items.Add(item);
        }

        return menu;
    }

    internal static void JumpTo(CodeTextEditor editor, int offset)
    {
        editor.TextArea.Caret.Offset = offset;
        editor.ScrollToLine(editor.TextArea.Caret.Line);
        editor.Focus();
    }

    // The editor as SymbolNavigator sees it.
    internal sealed class Target(CodeTextEditor editor) : INavigationTarget
    {
        public string Text => editor.Text;

        public int CaretOffset => editor.TextArea.Caret.Offset;

        public void JumpTo(int offset) => EditorNavigationMenus.JumpTo(editor, offset);

        public void ShowImplementations(IReadOnlyList<IImplementationLocation> implementations)
            => Show(BuildGoToImplementationMenu(implementations, editor));

        public void ShowReferences(IReadOnlyList<IDocumentHighlightSpan> references)
            => Show(BuildFindReferencesMenu(references, editor));

        private void Show(ContextMenu? menu)
        {
            if (menu is null) return;
            editor.ContextMenu = menu;
            menu.Open(editor);
        }
    }
}
