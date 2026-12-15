using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Invoklet.Avalonia.CodeTextEditor;
using TextMateSharp.Grammars;
using Xunit;

namespace Invoklet.IntegrationTests.Avalonia.CodeEditor;

public sealed class CSharpInterpolationHighlightingTests
{
    [AvaloniaTheory]
    [InlineData("@$\"", "\"", "{", "}", ThemeName.DarkPlus)]
    [InlineData("$@\"", "\"", "{", "}", ThemeName.LightPlus)]
    [InlineData("$\"", "\"", "{", "}", ThemeName.DarkPlus)]
    [InlineData("$$\"\"\"", "\"\"\"", "{{", "}}", ThemeName.DarkPlus)]
    public async Task Interpolation_UsesTheSameColorsAsCSharpCode(string start, string end, string open, string close, ThemeName theme)
    {
        const string expression = "string.Join(',', items.Select(item => item.Id + \"nested\"))";
        var ordinary = $"var value = {expression};\n";
        var interpolated = $"var sql = {start}text {open}{expression}{close} tail{end};";
        using var editor = new CodeTextEditor { Text = ordinary + interpolated, Foreground = Brushes.Gray };
        var window = new Window { Width = 1000, Height = 200, Content = editor };
        window.Show();
        try
        {
            editor.SetLanguage(theme, ".cs");
            var literal = ordinary.Length + interpolated.IndexOf("text", StringComparison.Ordinal);
            var literalColor = await IlHighlightingTests.SettledColorAsync(editor, literal, color => color is { } && color != Colors.Gray);
            Assert.NotNull(literalColor);
            Assert.NotEqual(Colors.Gray, literalColor);

            var ordinaryOffset = ordinary.IndexOf(expression, StringComparison.Ordinal);
            var interpolationOffset = ordinary.Length + interpolated.IndexOf(expression, StringComparison.Ordinal);
            foreach (var part in new[] { ".", "(", "=>", "items", "item.Id", "nested", ")", "','", "Join" })
            {
                var offset = expression.IndexOf(part, StringComparison.Ordinal);
                Assert.Equal(IlHighlightingTests.RenderedColor(editor, ordinaryOffset + offset),
                    IlHighlightingTests.RenderedColor(editor, interpolationOffset + offset));
            }
            Assert.Equal(literalColor, IlHighlightingTests.RenderedColor(editor,
                ordinary.Length + interpolated.IndexOf("tail", StringComparison.Ordinal)));
        }
        finally
        {
            window.Close();
        }
    }
}
