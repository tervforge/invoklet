using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Invoklet.Avalonia.CodeTextEditor;
using TextMateSharp.Grammars;
using Xunit;

namespace Invoklet.IntegrationTests.Avalonia.CodeEditor;

public sealed class TodoHighlightingTests
{
    [AvaloniaTheory]
    [InlineData(".cs", "//", "var literal = \"TODO: inside a string\";", ThemeName.DarkPlus, "#80CBE8")]
    [InlineData(".cs", "//", "var literal = \"TODO: inside a string\";", ThemeName.LightPlus, "#006580")]
    [InlineData(".vb", "'", "Dim literal As String = \"TODO: inside a string\"", ThemeName.DarkPlus, "#80CBE8")]
    public async Task Editor_TodoInComment_UsesTheThemeAccentForTheMarkerAndDescription(
        string extension, string commentPrefix, string code, ThemeName theme, string expectedColor)
    {
        var text = $"{commentPrefix} note tOdO: follow up\n{commentPrefix} TODO_LIST\n{code}";
        var accent = Color.Parse(expectedColor);
        using var editor = new CodeTextEditor { Text = text, Foreground = Brushes.Gray };
        var window = new Window { Width = 850, Height = 250, Content = editor };
        window.Show();
        try
        {
            editor.SetLanguage(theme, extension);
            Assert.Equal(accent, await IlHighlightingTests.SettledColorAsync(
                editor, text.IndexOf("tOdO", StringComparison.Ordinal), color => color == accent));
            Assert.Equal(accent, IlHighlightingTests.RenderedColor(editor, text.IndexOf("follow up", StringComparison.Ordinal)));

            foreach (var unchanged in new[] { "note", "TODO_LIST", "TODO: inside" })
            {
                var color = IlHighlightingTests.RenderedColor(editor, text.IndexOf(unchanged, StringComparison.Ordinal));
                Assert.NotNull(color);
                Assert.NotEqual(accent, color);
            }
        }
        finally
        {
            window.Close();
        }
    }
}
