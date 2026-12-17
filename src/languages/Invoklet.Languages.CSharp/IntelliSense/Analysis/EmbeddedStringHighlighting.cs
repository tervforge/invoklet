using System.Text;
using Invoklet.Contracts.IntelliSense;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;

namespace Invoklet.Languages.CSharp.IntelliSense.Analysis;

internal static class EmbeddedStringHighlighting
{
    internal const string ClueName = "clue";
    internal const string LanguageKey = "lang";
    internal const string MarkerPrefix = "//" + ClueName + ": `" + LanguageKey + "=";
    internal static IReadOnlyList<string> Languages { get; } = ["sql", "xml", "html", "json"];

    private static readonly Dictionary<string, Lazy<IGrammar?>> Grammars = Languages.ToDictionary(
        language => language, language => new Lazy<IGrammar?>(() => LoadGrammar(language)), StringComparer.OrdinalIgnoreCase);

    private static IGrammar? LoadGrammar(string language)
    {
        var options = new RegistryOptions(ThemeName.DarkPlus);
        var definition = options.GetLanguageByExtension("." + language);
        return definition is null ? null : new Registry(options).LoadGrammar(options.GetScopeByLanguageId(definition.Id));
    }

    internal static void AddTokens(string code, CSharpParseOptions options, List<ISemanticToken> result, CancellationToken ct)
    {
        if (!code.Contains(MarkerPrefix, StringComparison.OrdinalIgnoreCase)) return;

        var source = SourceText.From(code);
        var root = CSharpSyntaxTree.ParseText(source, options, cancellationToken: ct).GetRoot(ct);
        var targetLines = new Dictionary<int, string>();
        foreach (var trivia in root.DescendantTrivia())
        {
            if (!trivia.IsKind(SyntaxKind.SingleLineCommentTrivia)) continue;
            var marker = trivia.ToString().TrimEnd();
            if (!marker.StartsWith(MarkerPrefix, StringComparison.OrdinalIgnoreCase) || !marker.EndsWith('`')) continue;

            var language = marker[MarkerPrefix.Length..^1];
            if (!Grammars.ContainsKey(language)) continue;
            var line = source.Lines.GetLineFromPosition(trivia.SpanStart);
            if (string.IsNullOrWhiteSpace(source.ToString(TextSpan.FromBounds(line.Start, trivia.SpanStart))))
                targetLines.Add(line.LineNumber + 1, language);
        }
        if (targetLines.Count == 0) return;

        var strings = root.DescendantNodes(node => node is not InterpolatedStringExpressionSyntax)
            .OfType<ExpressionSyntax>()
            .Where(e => e is InterpolatedStringExpressionSyntax || e.IsKind(SyntaxKind.StringLiteralExpression))
            .Where(e => targetLines.ContainsKey(source.Lines.GetLineFromPosition(e.SpanStart).LineNumber))
            .GroupBy(e => source.Lines.GetLineFromPosition(e.SpanStart).LineNumber);

        foreach (var group in strings)
        {
            ct.ThrowIfCancellationRequested();
            var candidates = group.Take(2).ToArray();
            if (candidates is not [var expression] || expression.ContainsDiagnostics) continue;
            var statement = expression.Ancestors().FirstOrDefault(node =>
                node is StatementSyntax or FieldDeclarationSyntax or PropertyDeclarationSyntax);
            if (statement is not null && statement.DescendantNodes(node => node is not InterpolatedStringExpressionSyntax)
                .Count(node => node is InterpolatedStringExpressionSyntax || node.IsKind(SyntaxKind.StringLiteralExpression)) != 1)
                continue;
            var language = targetLines[group.Key];
            var projection = new StringProjection(language.Equals("json", StringComparison.OrdinalIgnoreCase) ? "null" : " ");
            projection.AppendExpression(expression, source);
            projection.AddTokens(Grammars[language], result, ct);
        }
    }

    private sealed class StringProjection(string interpolationPlaceholder)
    {
        private readonly StringBuilder _text = new();
        private readonly List<int> _offsets = [];

        public void AppendExpression(ExpressionSyntax expression, SourceText source)
        {
            if (expression is LiteralExpressionSyntax literal)
            {
                var token = literal.Token;
                var text = token.Text;
                if (token.IsKind(SyntaxKind.StringLiteralToken))
                {
                    var verbatim = text.StartsWith('@');
                    var start = verbatim ? 2 : 1;
                    Append(text.AsSpan(start, text.Length - start - 1), token.SpanStart + start, verbatim, false);
                }
                else
                {
                    var quotes = text.TakeWhile(ch => ch == '"').Count();
                    var start = token.SpanStart + quotes;
                    var end = token.Span.End - quotes;
                    var indent = 0;
                    if (token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken))
                    {
                        var opening = source.Lines.GetLineFromPosition(start);
                        var closing = source.Lines.GetLineFromPosition(end);
                        start = opening.EndIncludingLineBreak;
                        end = Math.Max(start, source.Lines[closing.LineNumber - 1].End);
                        indent = token.Span.End - quotes - closing.Start;
                    }
                    AppendRaw(source, TextSpan.FromBounds(start, end), indent);
                }
                return;
            }

            var interpolated = (InterpolatedStringExpressionSyntax)expression;
            var raw = interpolated.StringStartToken.IsKind(SyntaxKind.InterpolatedSingleLineRawStringStartToken) ||
                interpolated.StringStartToken.IsKind(SyntaxKind.InterpolatedMultiLineRawStringStartToken);
            var verbatimInterpolation = interpolated.StringStartToken.IsKind(SyntaxKind.InterpolatedVerbatimStringStartToken);
            var rawIndent = 0;
            if (interpolated.StringStartToken.IsKind(SyntaxKind.InterpolatedMultiLineRawStringStartToken))
            {
                var end = interpolated.StringEndToken.Span.End - 1;
                var line = source.Lines.GetLineFromPosition(end);
                for (var i = line.Start; i < end && source[i] is ' ' or '\t'; i++) rawIndent++;
            }

            foreach (var content in interpolated.Contents)
            {
                if (content is not InterpolatedStringTextSyntax part)
                {
                    // Keep surrounding identifiers separate and give JSON a value placeholder.
                    AppendUnmapped(interpolationPlaceholder);
                    continue;
                }
                var token = part.TextToken;
                if (raw)
                    AppendRaw(source, token.Span, rawIndent);
                else
                    Append(token.Text.AsSpan(), token.SpanStart, verbatimInterpolation, true);
            }
        }

        private void AppendRaw(SourceText source, TextSpan span, int indent)
        {
            var position = span.Start;
            while (position < span.End)
            {
                var line = source.Lines.GetLineFromPosition(position);
                var end = Math.Min(span.End, line.EndIncludingLineBreak);
                if (position == line.Start)
                    while (position < Math.Min(end, line.Start + indent) && source[position] is ' ' or '\t') position++;
                for (; position < end; position++)
                {
                    _text.Append(source[position]);
                    _offsets.Add(position);
                }
            }
        }

        private void Append(ReadOnlySpan<char> text, int start, bool verbatim, bool interpolated)
        {
            for (var i = 0; i < text.Length; i++)
            {
                var ch = text[i];
                if (i + 1 < text.Length && text[i + 1] == ch &&
                    (verbatim && ch == '"' || interpolated && ch is '{' or '}'))
                {
                    AppendUnmapped(ch.ToString());
                    i++;
                    continue;
                }
                if (ch == '\\' && !verbatim && i + 1 < text.Length)
                {
                    var length = 2;
                    var digits = text[i + 1] switch { 'x' or 'u' => 4, 'U' => 8, _ => 0 };
                    while (length < 2 + digits && i + length < text.Length && Uri.IsHexDigit(text[i + length])) length++;
                    var token = SyntaxFactory.ParseToken("\"" + text.Slice(i, length).ToString() + "\"");
                    AppendUnmapped(token.ValueText);
                    i += length - 1;
                    continue;
                }

                _text.Append(ch);
                _offsets.Add(start + i);
            }
        }

        private void AppendUnmapped(string value)
        {
            _text.Append(value);
            for (var i = 0; i < value.Length; i++) _offsets.Add(-1);
        }

        public void AddTokens(Lazy<IGrammar?> grammarSource, List<ISemanticToken> result, CancellationToken ct)
        {
            if (_text.Length is 0 or > 64 * 1024) return;
            var source = SourceText.From(_text.ToString());
            lock (grammarSource)
            {
                var grammar = grammarSource.Value;
                if (grammar is null) return;
                IStateStack? state = null;
                foreach (var line in source.Lines)
                {
                    ct.ThrowIfCancellationRequested();
                    var text = source.ToString(line.Span);
                    var tokenized = grammar.TokenizeLine(text.AsMemory(), state, TimeSpan.MaxValue);
                    state = tokenized.RuleStack;
                    foreach (var token in tokenized.Tokens)
                    {
                        var kind = Enumerable.Reverse(token.Scopes).Select(ScopeKind).FirstOrDefault(k => k != SemanticTokenKind.None);
                        var end = line.Start + Math.Min(text.Length, token.EndIndex);
                        for (var i = line.Start + token.StartIndex; i < end;)
                        {
                            var from = _offsets[i++];
                            if (from < 0) continue;
                            var length = 1;
                            while (i < end && _offsets[i] == from + length)
                            {
                                i++;
                                length++;
                            }
                            result.Add(new EmbeddedToken(from, length, kind == SemanticTokenKind.None ? SemanticTokenKind.EmbeddedText : kind));
                        }
                    }
                }
            }
        }

        private static SemanticTokenKind ScopeKind(string scope) =>
            scope.StartsWith("keyword.", StringComparison.Ordinal) || scope.StartsWith("storage.", StringComparison.Ordinal) ? SemanticTokenKind.Keyword :
            scope.StartsWith("comment.", StringComparison.Ordinal) ? SemanticTokenKind.EmbeddedComment :
            scope.StartsWith("entity.name.tag.", StringComparison.Ordinal) ? SemanticTokenKind.ClassName :
            scope.StartsWith("entity.other.attribute-name.", StringComparison.Ordinal) ||
                scope.StartsWith("support.type.property-name.", StringComparison.Ordinal) ? SemanticTokenKind.PropertyName :
            scope.StartsWith("constant.language.", StringComparison.Ordinal) ? SemanticTokenKind.Keyword :
            scope.StartsWith("string.", StringComparison.Ordinal) ? SemanticTokenKind.EmbeddedString :
            scope.StartsWith("constant.numeric.", StringComparison.Ordinal) ? SemanticTokenKind.EmbeddedNumber :
            scope.StartsWith("support.function.", StringComparison.Ordinal) ? SemanticTokenKind.MethodName :
            SemanticTokenKind.None;

        private sealed record EmbeddedToken(int StartOffset, int Length, SemanticTokenKind Kind) : ISemanticToken;
    }
}
