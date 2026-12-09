using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Invoklet.Avalonia.CodeTextEditor;
using Xunit;

namespace Invoklet.Runtime.UI.Tests.Avalonia.CodeEditor;

// The box a rename asks for the new name in: over the name, the old name selected, Enter takes only a
// possible identifier, Escape keeps the old name.
public class CodeTextEditorInlineNameTests
{
    private static void Press(TextBox box, Key key)
        => box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

    [AvaloniaFact]
    public async Task Enter_Should_TakeTheNewName_OnlyWhenItCanBeAnIdentifier()
    {
        var editor = new CodeTextEditor { Text = "int value = 1;", Height = 300 };
        var window = new Window { Width = 800, Height = 400, Content = editor };
        window.Show();
        try
        {
            editor.TextArea.Caret.Offset = "int va".Length;
            var asked = editor.AskNameInlineAsync("value");
            var box = editor.NameBoxForTests!.Box;
            Assert.Equal("value", box.SelectedText);

            box.Text = "2count";
            Press(box, Key.Enter);
            Assert.False(asked.IsCompleted);

            box.Text = "count";
            Press(box, Key.Enter);
            Assert.Equal("count", await asked);
            Assert.Null(editor.NameBoxForTests);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Escape_Should_KeepTheOldName()
    {
        var editor = new CodeTextEditor { Text = "int value = 1;", Height = 300 };
        var window = new Window { Width = 800, Height = 400, Content = editor };
        window.Show();
        try
        {
            var asked = editor.AskNameInlineAsync("value");
            Press(editor.NameBoxForTests!.Box, Key.Escape);
            Assert.Null(await asked);
        }
        finally { window.Close(); }
    }
}
