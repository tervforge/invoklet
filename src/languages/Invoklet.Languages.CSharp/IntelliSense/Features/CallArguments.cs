using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Invoklet.Languages.CSharp.IntelliSense.Features;

/// <summary>The argument list that signature help explains: a call, an object creation, a <c>base(</c>/<c>this(</c> constructor
/// initializer, the base type of a primary constructor, an attribute or an indexer. Attribute arguments are not
/// <see cref="ArgumentSyntax"/>, so the list is read through this one shape.</summary>
internal sealed class CallArguments
{
    private readonly SyntaxToken _open;
    private readonly SyntaxToken _close;
    private readonly IReadOnlyList<SyntaxToken> _separators;

    private CallArguments(SyntaxNode callLike, SyntaxNode list, IReadOnlyList<Argument> arguments, IReadOnlyList<SyntaxToken> separators)
    {
        CallLike = callLike;
        _open = list.GetFirstToken();
        // A list still being typed has a missing closing token, which GetLastToken skips by default.
        _close = list.GetLastToken(includeZeroWidth: true);
        Arguments = arguments;
        _separators = separators;
    }

    internal readonly record struct Argument(ExpressionSyntax Expression, string? Name, int SpanStart);

    internal SyntaxNode CallLike { get; }

    internal IReadOnlyList<Argument> Arguments { get; }

    internal static CallArguments? Of(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax n => From(n, n.ArgumentList),
        BaseObjectCreationExpressionSyntax { ArgumentList: { } list } n => From(n, list),
        ConstructorInitializerSyntax n => From(n, n.ArgumentList),
        PrimaryConstructorBaseTypeSyntax n => From(n, n.ArgumentList),
        ElementAccessExpressionSyntax n => From(n, n.ArgumentList),
        AttributeSyntax { ArgumentList: { } list } n => new(n, list,
            [.. list.Arguments.Select(a => new Argument(a.Expression, a.NameColon?.Name.Identifier.ValueText ?? a.NameEquals?.Name.Identifier.ValueText, a.SpanStart))],
            [.. list.Arguments.GetSeparators()]),
        _ => null,
    };

    private static CallArguments From(SyntaxNode callLike, BaseArgumentListSyntax list) => new(callLike, list,
        [.. list.Arguments.Select(a => new Argument(a.Expression, a.NameColon?.Name.Identifier.ValueText, a.SpanStart))],
        [.. list.Arguments.GetSeparators()]);

    internal bool Contains(int position) =>
        position >= _open.Span.End && (_close.IsMissing || position <= _close.SpanStart);

    internal int IndexAt(int position) => _separators.Count(separator => separator.SpanStart < position);

    // Right after the opening token or a `,`, or with the caret back at the start of a typed argument.
    internal bool IsSlotEmpty(int index, int position) => index >= Arguments.Count || position <= Arguments[index].SpanStart;
}
