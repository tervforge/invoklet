using Invoklet.Contracts.IntelliSense;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Invoklet.Languages.CSharp.IntelliSense.Completion.CompletionItems;

namespace Invoklet.Languages.CSharp.IntelliSense.Completion.Providers;

// After `break` or `continue` (C# 15) only a label fits: the labels of the loops around the caret, and for `break` of the
// switch statements too, up to the enclosing lambda, local function or member.
internal sealed class LoopLabelProvider : ICompletionProvider
{
    public SimpleCompletionList? Provide(CompletionRequest request)
    {
        var start = request.Offset - GetIdentifierPrefix(request.Code, request.Position).Length;
        var token = request.Root.FindToken(start);
        if (token.SpanStart >= start) token = token.GetPreviousToken();
        if (token.Parent is not (BreakStatementSyntax or ContinueStatementSyntax)
            || token.Kind() is not (SyntaxKind.BreakKeyword or SyntaxKind.ContinueKeyword))
            return null;

        var isBreak = token.IsKind(SyntaxKind.BreakKeyword);
        List<ICompletionItem> items = [];
        foreach (var node in token.Parent.Ancestors())
        {
            if (node is LabeledStatementSyntax labeled && IsTarget(labeled.Statement, isBreak))
            {
                var name = labeled.Identifier.ValueText;
                items.Add(new SimpleCompletionItem(
                    name, CompletionItemKind.Reference, [new DisplayTextSegment(name, SemanticTokenKind.None)],
                    Summary: null, SortText: $"{items.Count:D3}{name}", Priority: 1.0, UsingsToAdd: []));
            }
            if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax) break;
        }
        return new SimpleCompletionList(items, CompletionContextKind.Identifier);
    }

    private static bool IsTarget(StatementSyntax statement, bool isBreak) => statement switch
    {
        ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax => true,
        SwitchStatementSyntax => isBreak,
        _ => false,
    };
}
