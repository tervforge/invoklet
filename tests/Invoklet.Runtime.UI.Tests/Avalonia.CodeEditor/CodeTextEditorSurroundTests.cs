using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Invoklet.Avalonia.CodeTextEditor;
using Xunit;

namespace Invoklet.Runtime.UI.Tests.Avalonia.CodeEditor;

// Surround With in a real editor: the selected lines move into the template one level in, the
// template's first field is selected for typing, and the whole edit is one undo step.
public class CodeTextEditorSurroundTests
{
    [AvaloniaFact]
    public void SurroundWith_Should_IndentTheSelectedLines_AndSelectTheFirstField()
    {
        var editor = new CodeTextEditor { Text = "a();\r\n    b();\r\n    c();\r\nd();", Height = 300 };
        var window = new Window { Width = 800, Height = 400, Content = editor };
        window.Show();
        try
        {
            editor.Options.ConvertTabsToSpaces = true;
            editor.TextArea.Focus();
            editor.Select(editor.Text.IndexOf("b();", StringComparison.Ordinal), "b();\r\n    c();".Length);
            editor.SurroundWith("if (${1:condition})\n{\n$selected$\n}${0}");

            Assert.Equal("a();\r\n    if (condition)\r\n    {\r\n        b();\r\n        c();\r\n    }\r\nd();", editor.Text);
            Assert.Equal("condition", editor.SelectedText);

            editor.Undo();
            Assert.Equal("a();\r\n    b();\r\n    c();\r\nd();", editor.Text);
        }
        finally { window.Close(); }
    }
}
