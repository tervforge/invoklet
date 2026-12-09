using Invoklet.Avalonia.CodeTextEditor.Highlighting;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;
using Xunit;

namespace Invoklet.NonUI.Tests.Avalonia.CodeEditor.Highlighting;

// The C# 15 declarations the bundled C# grammar predates, checked by the TextMate scopes the editor's registry assigns.
public class CSharpGrammarTests
{
    private sealed record Token(string Text, IReadOnlyList<string> Scopes)
    {
        public bool Has(string scopePrefix) => Scopes.Any(s => s.StartsWith(scopePrefix, StringComparison.Ordinal));
    }

    private static List<Token> Tokenize(string source)
    {
        var grammar = new Registry(new InvokletRegistryOptions(new RegistryOptions(ThemeName.DarkPlus))).LoadGrammar(CSharpGrammar.ScopeName);
        Assert.NotNull(grammar);
        var result = new List<Token>();
        IStateStack? state = null;
        foreach (var line in source.Split('\n'))
        {
            var tokenized = grammar.TokenizeLine(line, state, TimeSpan.MaxValue);
            result.AddRange(tokenized.Tokens
                .Select(t => new Token(line.Substring(t.StartIndex, Math.Min(t.EndIndex, line.Length) - t.StartIndex), t.Scopes)));
            state = tokenized.RuleStack;
        }
        return result;
    }

    private static Token Find(List<Token> tokens, string text) =>
        tokens.FirstOrDefault(t => t.Text == text) ?? tokens.First(t => t.Text.Contains(text, StringComparison.Ordinal));

    [Fact]
    public void Grammar_Should_ExtendTheBundledCSharpGrammar()
    {
        var raw = CSharpGrammar.Load();

        Assert.NotNull(raw);
        Assert.Equal(CSharpGrammar.ScopeName, raw.GetScopeName());
    }

    [Theory]
    [InlineData("public union Pet(Cat, Dog);")]
    [InlineData("union Pet(Cat, Dog);")]
    [InlineData("class Zoo\n{\n    internal union Pet(Cat, Dog);\n}")]
    public void UnionDeclaration_Should_ScopeTheKeywordAndTheName(string source)
    {
        var tokens = Tokenize(source);

        Assert.True(Find(tokens, "union").Has("storage.type"));
        Assert.True(Find(tokens, "Pet").Has("entity.name.type"));
    }

    [Theory]
    [InlineData("public closed class Shape;")]
    [InlineData("closed abstract record Shape;")]
    [InlineData("namespace Shapes\n{\n    public closed partial class Shape { }\n}")]
    public void ClosedModifier_Should_BeAModifier(string source)
    {
        var tokens = Tokenize(source);

        Assert.True(Find(tokens, "closed").Has("storage.modifier"));
    }

    [Theory]
    [InlineData("var union = 1;", "union")]
    [InlineData("var closed = true;", "closed")]
    [InlineData("if (door.closed) Console.WriteLine(union);", "closed")]
    [InlineData("if (door.closed) Console.WriteLine(union);", "union")]
    public void TheWords_Should_StayIdentifiers_OutsideADeclaration(string source, string word)
    {
        var token = Find(Tokenize(source), word);

        Assert.False(token.Has("storage"));
        Assert.False(token.Has("keyword"));
    }
}
