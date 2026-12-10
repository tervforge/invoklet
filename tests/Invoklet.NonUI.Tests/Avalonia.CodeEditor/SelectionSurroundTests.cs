using Invoklet.Avalonia.CodeTextEditor;
using Xunit;

namespace Invoklet.NonUI.Tests.Avalonia.CodeEditor;

[Trait("Platform", "Independent")]
public class SelectionSurroundTests
{
    private const string If = "if (${1:condition})\n{\n$selected$\n}${0}";

    // '[' and ']' mark the selection, '|' the caret; returns the text with the expansion's template in place.
    private static string Surround(string marked, string template = If)
    {
        var text = marked.Replace("|", "").Replace("[", "").Replace("]", "");
        int start, end;
        if (marked.Contains('|'))
        {
            start = end = marked.IndexOf('|');
        }
        else
        {
            start = marked.IndexOf('[');
            end = marked.IndexOf(']') - 1;
        }
        var expansion = SelectionSurround.Compute(text, start, end, template);
        return text.Remove(expansion.Offset, expansion.Length).Insert(expansion.Offset, expansion.Template);
    }

    [Fact]
    public void Compute_Should_SurroundTheCaretLine_WhenNothingIsSelected()
    {
        Assert.Equal("a();\nif (${1:condition})\n{\n\tb();\n}${0}\nc();", Surround("a();\nb|();\nc();"));
    }

    [Fact]
    public void Compute_Should_IndentTheSelectedLinesRelativeToTheFirst_AndKeepTheFirstLinesIndentation()
    {
        Assert.Equal("    if (${1:condition})\n{\n\ta();\n\t    b();\n\n}${0}\nc();",
            Surround("    [a();\n        b();\n\n]c();"));
    }

    [Fact]
    public void Compute_Should_KeepWindowsLineEndingsOutsideTheSelection()
    {
        Assert.Equal("a();\r\n{\n\tb();\n}${0}\r\nc();", Surround("a();\r\n[b();]\r\nc();", "{\n$selected$\n}${0}"));
    }
}
