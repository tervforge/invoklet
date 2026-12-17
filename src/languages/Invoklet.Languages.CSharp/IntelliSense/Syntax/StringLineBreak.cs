using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Invoklet.Languages.CSharp.IntelliSense.Syntax;

internal static class StringLineBreak
{
    internal readonly record struct Edit(TextSpan Span, string Text, int Caret);

    internal static Edit? Create(string code, int caret, string newline, CSharpParseOptions options)
    {
        if (caret <= 0 || caret > code.Length || !code.Contains('"')) return null;
        var source = SourceText.From(code);
        var root = CSharpSyntaxTree.ParseText(source, options).GetRoot();
        var token = root.FindToken(caret - 1);
        var expression = token.Parent?.AncestorsAndSelf().OfType<ExpressionSyntax>().FirstOrDefault(e =>
            e is InterpolatedStringExpressionSyntax || e is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression));

        if (expression is LiteralExpressionSyntax literal)
        {
            if (token.IsKind(SyntaxKind.StringLiteralToken))
                return EditLiteral(literal.Token, source, caret, newline, options);
            if (token.IsKind(SyntaxKind.SingleLineRawStringLiteralToken) || token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken))
            {
                var quotes = token.Text.TakeWhile(c => c == '"').Count();
                return EditRaw(token.Span, token.SpanStart + quotes, token.Span.End - quotes,
                    token.IsKind(SyntaxKind.MultiLineRawStringLiteralToken), source, caret, newline, options);
            }
        }

        if (expression is not InterpolatedStringExpressionSyntax interpolated || interpolated.ContainsDiagnostics) return null;
        var start = interpolated.StringStartToken;
        var end = interpolated.StringEndToken;
        if (caret < start.Span.End || caret > end.SpanStart ||
            interpolated.Contents.OfType<InterpolationSyntax>().Any(hole => caret > hole.SpanStart && caret < hole.Span.End))
            return null;

        if (start.IsKind(SyntaxKind.InterpolatedSingleLineRawStringStartToken) ||
            start.IsKind(SyntaxKind.InterpolatedMultiLineRawStringStartToken))
            return EditRaw(interpolated.Span, start.Span.End, end.SpanStart,
                start.IsKind(SyntaxKind.InterpolatedMultiLineRawStringStartToken), source, caret, newline, options);

        if (start.IsKind(SyntaxKind.InterpolatedVerbatimStringStartToken))
        {
            var text = interpolated.Contents.OfType<InterpolatedStringTextSyntax>()
                .FirstOrDefault(part => caret > part.SpanStart && caret < part.Span.End);
            if (text is not null && InsidePair(text.TextToken.Text, caret - text.SpanStart, '"', '{', '}')) return null;
            return Insert(caret, newline);
        }

        return EditInterpolation(interpolated, caret, newline, options);
    }

    private static Edit? EditLiteral(SyntaxToken token, SourceText source, int caret, string newline, CSharpParseOptions options)
    {
        if (token.ContainsDiagnostics) return null;
        var text = token.Text;
        var offset = caret - token.SpanStart;
        var verbatim = text.StartsWith('@');
        var first = verbatim ? 2 : 1;
        if (offset < first || offset >= text.Length) return null;
        if (verbatim) return InsidePair(text, offset - first, '"', contentStart: first) ? null : Insert(caret, newline);

        var left = SyntaxFactory.ParseToken("\"" + text[first..offset] + "\"");
        var right = SyntaxFactory.ParseToken("\"" + text[offset..]);
        if (left.ContainsDiagnostics || right.ContainsDiagnostics || left.ValueText + right.ValueText != token.ValueText) return null;

        var indent = IndentAt(source, token.SpanStart);
        if (options.LanguageVersion >= LanguageVersion.CSharp11 && !token.ValueText.Any(c => c is '\r' or '\n'))
        {
            var longest = 0;
            var run = 0;
            foreach (var ch in token.ValueText)
            {
                run = ch == '"' ? run + 1 : 0;
                longest = Math.Max(longest, run);
            }
            var delimiter = new string('"', Math.Max(3, longest + 1));
            var prefix = delimiter + newline + indent + left.ValueText + newline + indent;
            var replacement = prefix + right.ValueText + newline + indent + delimiter;
            if (SyntaxFactory.ParseExpression(replacement, options: options) is LiteralExpressionSyntax raw &&
                !raw.ContainsDiagnostics && raw.Token.ValueText == left.ValueText + newline + right.ValueText)
                return new Edit(token.Span, replacement, token.SpanStart + prefix.Length);
        }

        var escapedNewline = newline.Replace("\r", "\\r").Replace("\n", "\\n");
        var before = "(\"" + text[first..offset] + escapedNewline + "\" +" + newline + indent + "\"";
        return new Edit(token.Span, before + text[offset..] + ")", token.SpanStart + before.Length);
    }

    private static Edit? EditInterpolation(InterpolatedStringExpressionSyntax expression, int caret, string newline, CSharpParseOptions options)
    {
        var replacement = new System.Text.StringBuilder("$@\"");
        int? newCaret = null;
        foreach (var content in expression.Contents)
        {
            if (caret == content.SpanStart)
            {
                replacement.Append(newline);
                newCaret = replacement.Length;
            }
            if (content is InterpolatedStringTextSyntax part)
            {
                if (caret > part.SpanStart && caret < part.Span.End)
                {
                    var offset = caret - part.SpanStart;
                    if (!DecodeInterpolation(part.TextToken.Text[..offset], options, out var left) ||
                        !DecodeInterpolation(part.TextToken.Text[offset..], options, out var right) ||
                        left + right != part.TextToken.ValueText)
                        return null;
                    replacement.Append(left.Replace("\"", "\"\"")).Append(newline);
                    newCaret = replacement.Length;
                    replacement.Append(right.Replace("\"", "\"\""));
                }
                else
                {
                    replacement.Append(part.TextToken.ValueText.Replace("\"", "\"\""));
                }
            }
            else
            {
                replacement.Append(content.ToString());
            }
        }
        if (caret == expression.StringEndToken.SpanStart)
        {
            replacement.Append(newline);
            newCaret = replacement.Length;
        }
        replacement.Append('"');
        var text = replacement.ToString();
        if (newCaret is not { } position ||
            SyntaxFactory.ParseExpression(text, options: options) is not InterpolatedStringExpressionSyntax converted ||
            converted.ContainsDiagnostics ||
            !expression.Contents.OfType<InterpolationSyntax>().Select(h => h.ToString())
                .SequenceEqual(converted.Contents.OfType<InterpolationSyntax>().Select(h => h.ToString())))
            return null;

        return new Edit(expression.Span, text, expression.SpanStart + position);
    }

    private static bool DecodeInterpolation(string text, CSharpParseOptions options, out string value)
    {
        if (SyntaxFactory.ParseExpression("$\"" + text + "\"", options: options) is InterpolatedStringExpressionSyntax expression &&
            !expression.ContainsDiagnostics && expression.Contents is [InterpolatedStringTextSyntax part])
        {
            value = part.TextToken.ValueText;
            return true;
        }
        value = "";
        return false;
    }

    private static Edit? EditRaw(TextSpan span, int start, int end, bool multiline,
        SourceText source, int caret, string newline, CSharpParseOptions options)
    {
        var original = source.ToString(span);
        if (caret < start || caret > end) return null;
        var offset = caret - span.Start;
        if (!multiline)
        {
            var pad = newline + IndentAt(source, span.Start);
            var before = source.ToString(TextSpan.FromBounds(span.Start, start)) + pad +
                source.ToString(TextSpan.FromBounds(start, caret)) + pad;
            var replacement = before + source.ToString(TextSpan.FromBounds(caret, end)) + pad +
                source.ToString(TextSpan.FromBounds(end, span.End));
            return SyntaxFactory.ParseExpression(replacement, options: options).ContainsDiagnostics
                ? null
                : new Edit(span, replacement, span.Start + before.Length);
        }

        var closingLine = source.Lines.GetLineFromPosition(span.End - 1);
        var closingText = source.ToString(closingLine.Span);
        var indent = closingText[..(closingText.Length - closingText.TrimStart(' ', '\t').Length)];
        var line = source.Lines.GetLineFromPosition(caret);
        if (line.LineNumber <= source.Lines.GetLineFromPosition(span.Start).LineNumber ||
            line.LineNumber >= closingLine.LineNumber || caret - line.Start < indent.Length) return null;
        var insertion = newline + indent;
        return SyntaxFactory.ParseExpression(original.Insert(offset, insertion), options: options).ContainsDiagnostics
            ? null
            : Insert(caret, insertion);
    }

    // An odd number of matching characters before the caret means it splits an escaped pair.
    private static bool InsidePair(string text, int offset, params char[] pairs)
        => InsidePair(text, offset, pairs, 0);

    private static bool InsidePair(string text, int offset, char pair, int contentStart)
        => InsidePair(text, offset + contentStart, [pair], contentStart);

    private static bool InsidePair(string text, int offset, char[] pairs, int contentStart)
    {
        if (offset <= contentStart || offset >= text.Length || !pairs.Contains(text[offset]) || text[offset] != text[offset - 1])
            return false;
        var before = offset - 1;
        while (before >= contentStart && text[before] == text[offset]) before--;
        return (offset - before) % 2 == 0;
    }

    private static string IndentAt(SourceText text, int offset)
    {
        var line = text.ToString(text.Lines.GetLineFromPosition(offset).Span);
        return line[..(line.Length - line.TrimStart(' ', '\t').Length)];
    }

    private static Edit Insert(int caret, string text) => new(new TextSpan(caret, 0), text, caret + text.Length);
}
