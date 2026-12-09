using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Invoklet.Languages.CSharp.IntelliSense.Analysis;

/// <summary>The <c>name:</c> hints before arguments whose meaning the call does not show: a literal, <c>null</c> or
/// <c>default</c> passed by position to a call of two or more arguments. A named argument, a single argument and
/// parameters named only apart by a trailing number (<c>arg1</c>, <c>arg2</c>) get none.</summary>
internal static class ParameterNameHints
{
    // Offsets are in the analysis document.
    internal static IEnumerable<(int Offset, string Text)> Compute(SemanticModel model, SyntaxNode root, CancellationToken ct)
    {
        foreach (var list in root.DescendantNodes().OfType<ArgumentListSyntax>())
        {
            if (list.Arguments.Count < 2 || list.Parent is null) continue;
            var arguments = model.GetOperation(list.Parent, ct) switch
            {
                IInvocationOperation invocation => invocation.Arguments,
                IObjectCreationOperation creation => creation.Arguments,
                _ => [],
            };
            foreach (var operation in arguments)
            {
                if (operation.Parameter is not { } parameter || parameter.Name.Length == 0 || IsNumbered(parameter)) continue;
                // An expanded `params` array is one argument operation over its values; only the first is named.
                var first = operation.Syntax as ArgumentSyntax
                    ?? (operation.Value as IArrayCreationOperation)?.Initializer?.ElementValues.FirstOrDefault()?.Syntax.Parent as ArgumentSyntax;
                if (first is null || first.Parent != list || first.NameColon is not null || !IsUninformative(first.Expression)) continue;
                yield return (first.SpanStart, parameter.Name + ": ");
            }
        }
    }

    private static bool IsUninformative(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax or InterpolatedStringExpressionSyntax => true,
        PrefixUnaryExpressionSyntax { Operand: LiteralExpressionSyntax } unary => unary.IsKind(SyntaxKind.UnaryMinusExpression),
        _ => false,
    };

    private static bool IsNumbered(IParameterSymbol parameter)
    {
        if (!char.IsDigit(parameter.Name[^1])) return false;
        var stem = parameter.Name.TrimEnd("0123456789".ToCharArray());
        var siblings = parameter.ContainingSymbol switch
        {
            IMethodSymbol method => method.Parameters,
            IPropertySymbol property => property.Parameters,
            _ => [],
        };
        return siblings.Count(p => p.Name.TrimEnd("0123456789".ToCharArray()) == stem) > 1;
    }
}
