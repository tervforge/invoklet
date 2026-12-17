using Invoklet.Contracts.IntelliSense;
using Invoklet.Languages.CSharp.IntelliSense.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Invoklet.Languages.CSharp.IntelliSense.Completion.Providers;

internal sealed class CommentMarkerProvider : ICompletionProvider
{
    private const string Clue = "clue:";
    private const string Language = "lang";
    private const string Sql = "sql";

    public SimpleCompletionList? Provide(CompletionRequest request)
    {
        if (request.Offset < 2 || request.Position < 2) return null;
        var comment = request.Root.FindTrivia(request.Offset - 1);
        if (!comment.IsKind(SyntaxKind.SingleLineCommentTrivia)) return null;

        var length = request.Offset - comment.SpanStart - 2;
        if (length < 0 || length > request.Position - 2) return null;
        var start = request.Position - length;
        var commentText = request.Code.AsSpan(start, length);
        var prefix = commentText.TrimStart();
        var lineStart = request.Code.LastIndexOf('\n', start - 2) + 1;
        var standalone = request.Code.AsSpan(lineStart, start - 2 - lineStart).Trim().IsEmpty;

        List<ICompletionItem> items = [];
        if ("TODO".AsSpan().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            items.Add(Item("TODO:", " TODO: ${0}", length - prefix.Length));
        if (!standalone) return Result(items);

        if ("clue".AsSpan().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            items.Add(Item("clue: `lang=sql`", EmbeddedSql.Marker[2..] + "${0}", length - prefix.Length));
        }
        else if (prefix.StartsWith(Clue, StringComparison.OrdinalIgnoreCase))
        {
            var directive = prefix[Clue.Length..].TrimStart();
            if (directive.StartsWith('`')) directive = directive[1..];

            var closingQuote = request.Position < request.Code.Length && request.Code[request.Position] == '`' ? "" : "`";
            if (Language.AsSpan().StartsWith(directive, StringComparison.OrdinalIgnoreCase))
            {
                items.Add(Item("lang=", "clue: `lang=${0}" + closingQuote, length - directive.Length));
            }
            else if (directive.StartsWith("lang=", StringComparison.OrdinalIgnoreCase))
            {
                var value = directive[5..].TrimStart();
                if (Sql.AsSpan().StartsWith(value, StringComparison.OrdinalIgnoreCase))
                    items.Add(Item(Sql, "clue: `lang=sql" + closingQuote + "${0}", length - value.Length));
            }
        }
        return Result(items);
    }

    private static SimpleCompletionItem Item(string label, string template, int replaceBefore) =>
        new(label, CompletionItemKind.Snippet, [], null, label, 1, [], InsertTemplate: template,
            Source: CompletionSourceKind.Template, ReplaceBefore: replaceBefore);

    private static SimpleCompletionList? Result(List<ICompletionItem> items) =>
        items.Count == 0 ? null : new SimpleCompletionList(items, CompletionContextKind.CommentMarker);
}
