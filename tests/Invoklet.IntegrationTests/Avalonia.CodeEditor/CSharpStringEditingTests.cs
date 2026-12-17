using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Invoklet.Avalonia.Themes;
using Invoklet.Contracts;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Languages.CSharp.IntelliSense;
using Invoklet.Languages.CSharp.IntelliSense.Analysis;
using Invoklet.Languages.CSharp.IntelliSense.Syntax;
using Invoklet.Services;
using Invoklet.Services.BuildCache;
using Invoklet.Services.Preferences;
using Invoklet.UserControls;
using Invoklet.UserControls.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Invoklet.IntegrationTests.Avalonia.CodeEditor;

public sealed class CSharpStringEditingTests
{
    [Theory]
    [InlineData("var s = \"ab|cd\";", "\n", "ab\ncd")]
    [InlineData("var s = \"|\";", "\n", "\n")]
    [InlineData("var s = \"a\\\"|b\";", "\r\n", "a\"\r\nb")]
    [InlineData("var s = @\"ab|cd\";", "\n", "ab\ncd")]
    [InlineData("var s = \"\"\"ab|cd\"\"\";", "\n", "ab\ncd")]
    [InlineData("var s = \"\"\"\n    ab|cd\n    \"\"\";", "\n", "ab\ncd")]
    public void Enter_InsertsExactlyOneLineBreak(string marked, string newline, string expected)
    {
        var (code, caret) = Unmark(marked);
        var edit = AssertEdit(code, caret, newline);
        var changed = Apply(code, edit);
        var literal = Assert.Single(CSharpSyntaxTree.ParseText(changed, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<LiteralExpressionSyntax>());
        Assert.False(literal.ContainsDiagnostics);
        Assert.Equal(expected, literal.Token.ValueText);
    }

    [Fact]
    public void Enter_WithCSharp10_PreservesStringExpressionPrecedence()
    {
        var edit = StringLineBreak.Create("\"ab\".Length", 2, "\n", new CSharpParseOptions(LanguageVersion.CSharp10));
        Assert.NotNull(edit);
        Assert.Equal("(\"a\\n\" +\n\"b\").Length", Apply("\"ab\".Length", edit.Value));
    }

    [Theory]
    [InlineData("@$\"ab|{value:X}cd\"", "@$")]
    [InlineData("$@\"ab|{value:X}cd\"", "$@")]
    [InlineData("$\"ab|{value:X}cd\"", "$@")]
    [InlineData("$\"a\\\"{{b}}|{value:X}cd\"", "$@")]
    [InlineData("$\"ab{|value:X}cd\"", null)]
    [InlineData("@\"ab\"|\"cd\"", null)]
    [InlineData("\"ab\\|ncd\"", null)]
    [InlineData("$$\"\"\"ab|{{value:X}}cd\"\"\"", "$$")]
    public void Enter_RespectsInterpolationBoundaries(string marked, string? prefix)
    {
        var (code, caret) = Unmark(marked);
        var edit = StringLineBreak.Create(code, caret, "\n", CSharpParseOptions.Default);
        if (prefix is null)
        {
            Assert.Null(edit);
            return;
        }

        Assert.NotNull(edit);
        var changed = Apply(code, edit.Value);
        Assert.StartsWith(prefix, changed);
        var syntax = Assert.IsType<InterpolatedStringExpressionSyntax>(SyntaxFactory.ParseExpression(changed));
        Assert.False(syntax.ContainsDiagnostics);
        Assert.Contains("\n", changed);
        Assert.Equal("value:X", Assert.Single(syntax.Contents.OfType<InterpolationSyntax>()).ToString().Trim('{', '}'));
    }

    [Theory]
    [InlineData("//clue: `lang=sql`\nvar query = \"SELECT * FROM users WHERE id = 42\";")]
    [InlineData("//clue: `lang=sql`\nvar query = \"\"\"\n    SELECT * FROM users WHERE id = 42\n    \"\"\";")]
    [InlineData("//clue: `lang=sql`\nvar query = @$\"SELECT * FROM users WHERE id = 42 AND tenant = {tenant}\";")]
    [InlineData("//clue: `lang=sql`\nvar query = $@\"SELECT * FROM users WHERE id = 42 AND tenant = {tenant}\";")]
    [InlineData("//clue: `lang=sql`\nvar query = $$\"\"\"SELECT * FROM users WHERE id = 42 AND tenant = {{tenant}}\"\"\";")]
    public void SqlMarker_ColoursSqlAndLeavesCSharpInterpolationUntouched(string code)
    {
        var result = new List<ISemanticToken>();
        EmbeddedStringHighlighting.AddTokens(code, CSharpParseOptions.Default, result, TestContext.Current.CancellationToken);

        Assert.Contains(result, t => t.Kind == SemanticTokenKind.Keyword && code.AsSpan(t.StartOffset, t.Length).SequenceEqual("SELECT"));
        Assert.Contains(result, t => t.Kind == SemanticTokenKind.EmbeddedNumber && code.AsSpan(t.StartOffset, t.Length).SequenceEqual("42"));
        var interpolation = code.IndexOf("{tenant", StringComparison.Ordinal);
        if (interpolation >= 0)
            Assert.DoesNotContain(result, t => t.StartOffset <= interpolation && t.StartOffset + t.Length > interpolation);
    }

    [Theory]
    [InlineData("xml", "<entry id=\"sample\" />", "entry", SemanticTokenKind.ClassName)]
    [InlineData("xml", "<entry id=\"sample\" />", "id", SemanticTokenKind.PropertyName)]
    [InlineData("html", "<strong title=\"sample\">Text</strong>", "strong", SemanticTokenKind.ClassName)]
    [InlineData("html", "<strong title=\"sample\">Text</strong>", "title", SemanticTokenKind.PropertyName)]
    [InlineData("json", "{ \"name\": \"sample\", \"total\": 42 }", "name", SemanticTokenKind.PropertyName)]
    [InlineData("json", "{ \"name\": \"sample\", \"total\": 42 }", "42", SemanticTokenKind.EmbeddedNumber)]
    public void LanguageClue_UsesTheSelectedGrammar(string language, string content, string word, SemanticTokenKind kind)
    {
        var code = $"//clue: `lang={language}`\nvar text = \"\"\"{content}\"\"\";";
        var result = new List<ISemanticToken>();

        EmbeddedStringHighlighting.AddTokens(code, CSharpParseOptions.Default, result, TestContext.Current.CancellationToken);

        var offset = code.IndexOf(word, code.IndexOf("\"\"\"", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains(result, token => token.Kind == kind && token.StartOffset <= offset
            && token.StartOffset + token.Length >= offset + word.Length);
    }

    [Fact]
    public void JsonClue_SkipsInterpolationAndContinuesHighlightingAfterIt()
    {
        const string code = "//clue: `lang=json`\nvar text = $$\"\"\"{ \"first\": {{value}}, \"second\": 42 }\"\"\";";
        var result = new List<ISemanticToken>();

        EmbeddedStringHighlighting.AddTokens(code, CSharpParseOptions.Default, result, TestContext.Current.CancellationToken);

        var start = code.IndexOf("{{value}}", StringComparison.Ordinal);
        Assert.DoesNotContain(result, token => token.StartOffset < start + "{{value}}".Length && token.StartOffset + token.Length > start);
        Assert.Contains(result, token => token.Kind == SemanticTokenKind.EmbeddedNumber
            && code.AsSpan(token.StartOffset, token.Length).SequenceEqual("42"));
    }

    [Theory]
    [InlineData("//clue: `lang=yaml`\nvar text = \"key: 1\";")]
    [InlineData("//clue: `lang=sq`\nvar sql = \"SELECT 1\";")]
    [InlineData("// lang=sql\nvar sql = \"SELECT 1\";")]
    [InlineData("//clue: `lang=sql`\n\nvar sql = \"SELECT 1\";")]
    [InlineData("var text = \"//clue: `lang=sql`\";\nvar sql = \"SELECT 1\";")]
    [InlineData("//clue: `lang=sql`\nvar sql = \"SELECT \" +\n    \"1\";")]
    public void SqlMarker_IgnoresUnattachedAndAmbiguousExpressions(string code)
    {
        var result = new List<ISemanticToken>();
        EmbeddedStringHighlighting.AddTokens(code, CSharpParseOptions.Default, result, TestContext.Current.CancellationToken);
        Assert.Empty(result);
    }


    [AvaloniaFact]
    public void Enter_InTheScriptTab_UpdatesTheLiteralAndUndoesInOneStep()
    {
        var (viewModel, control) = CreateScriptTab();
        using var vm = viewModel;
        using var tab = control;
        var host = new Window { Width = 800, Height = 600, Content = tab };
        host.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var editor = tab.State.Editor;
            var (code, caret) = Unmark("var sql = @$\"a|b{id}\";");
            editor.Text = code;
            editor.TextArea.Caret.Offset = caret;
            Assert.True(editor.TextArea.Focus());

            host.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);

            var newline = global::AvaloniaEdit.Document.TextUtilities.GetNewLineFromDocument(editor.Document, 1);
            Assert.Equal(code.Insert(caret, newline), editor.Text);
            Assert.Equal(caret + newline.Length, editor.CaretOffset);
            editor.Document.UndoStack.Undo();
            Assert.Equal(code, editor.Text);
        }
        finally
        {
            host.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("//to|", "// TODO: |")]
    [InlineData("    // cl|", "    //clue: `lang=sql`|")]
    [InlineData("//clue: la|", "//clue: `lang=|`")]
    [InlineData("//clue: `lang=|`", "//clue: `lang=sql|`")]
    [InlineData("//clue: `lang=sq|`", "//clue: `lang=sql|`")]
    [InlineData("//clue: `lang=|`", "//clue: `lang=xml|`", "x")]
    [InlineData("//clue: `lang=|`", "//clue: `lang=html|`", "h")]
    [InlineData("//clue: `lang=|`", "//clue: `lang=json|`", "j")]
    [InlineData("//|", "// TODO: |", "t")]
    [InlineData("//clue: |", "//clue: `lang=|`", "l")]
    [InlineData("//clue: `lang=|`", "//clue: `lang=sql|`", "s")]
    public async Task Completion_InAComment_InsertsTheMarkerOrDirectivePart(string marked, string expected, string? typed = null)
    {
        var (viewModel, control) = CreateScriptTab();
        using var vm = viewModel;
        using var tab = control;
        var host = new Window { Width = 800, Height = 600, Content = tab };
        host.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var editor = tab.State.Editor;
            var (code, caret) = Unmark(marked);
            editor.Text = code;
            editor.TextArea.Caret.Offset = caret;
            Assert.True(editor.TextArea.Focus());

            editor.CompletionGesture = new KeyGesture(Key.Space, KeyModifiers.Control);
            if (typed is null)
                host.KeyPress(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, null);
            else
                host.KeyTextInput(typed);
            await editor.CompletionTask;
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.IsCompletionWindowOpen);
            host.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);

            var (expectedCode, expectedCaret) = Unmark(expected);
            Assert.Equal(expectedCode, editor.Text);
            Assert.Equal(expectedCaret, editor.CaretOffset);
        }
        finally
        {
            host.Close();
        }
    }

    private static (EditorTabItemViewModel ViewModel, EditorsTabItemControl Control) CreateScriptTab()
    {
        var prefs = new Mock<IPreferencesService>();
        prefs.Setup(p => p.Editor).Returns(new EditorSettings());
        prefs.Setup(p => p.CSharp).Returns(new CSharpLanguageSettings());
        prefs.Setup(p => p.Keyboard).Returns(new KeyboardSettings());
        prefs.Setup(p => p.Layout).Returns(new LayoutSettings());
        prefs.Setup(p => p.Session).Returns(new SessionSettings());
        var theme = new Mock<IThemeService>();
        theme.Setup(t => t.CurrentTheme).Returns(new ActiveTheme(
            new InterfaceTheme("Test", ThemeVariant.Dark, true),
            new EditorTheme("Test", TextMateSharp.Grammars.ThemeName.DarkPlus, true)));
        var vm = new EditorTabItemViewModel(null, [], prefs.Object, new Mock<IEditorTabActions>().Object);
        var tab = new EditorsTabItemControl(vm, theme.Object, new Mock<IWindowService>().Object,
            new Mock<ILanguageHostRegistry>().Object, prefs.Object,
            new CSharpIntelliSenseService([], NullLogger<CSharpIntelliSenseService>.Instance), new Mock<IBuildCacheService>().Object);
        return (vm, tab);
    }

    private static (string Code, int Caret) Unmark(string input)
    {
        var caret = input.IndexOf('|');
        return (input.Remove(caret, 1), caret);
    }

    private static StringLineBreak.Edit AssertEdit(string code, int caret, string newline)
    {
        var edit = StringLineBreak.Create(code, caret, newline, CSharpParseOptions.Default);
        Assert.NotNull(edit);
        return edit.Value;
    }

    private static string Apply(string code, StringLineBreak.Edit edit) =>
        code.Remove(edit.Span.Start, edit.Span.Length).Insert(edit.Span.Start, edit.Text);
}
