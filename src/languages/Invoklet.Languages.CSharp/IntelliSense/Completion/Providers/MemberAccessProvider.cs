using Invoklet.Contracts.IntelliSense;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Invoklet.Languages.CSharp.IntelliSense.Completion.CompletionItems;

namespace Invoklet.Languages.CSharp.IntelliSense.Completion.Providers;

// After `x.`, `x?.`, `Type.` or `Namespace.` — and on an explicit invoke right after a dot, which
// behaves like typing the dot rather than listing every name and keyword in scope.
internal sealed class MemberAccessProvider : ICompletionProvider
{
    // The user's offset of a document offset on the caret's line, which the projection leaves where it is.
    private static int UserOffsetOf(int documentOffset, CompletionRequest request) => request.Position - (request.Offset - documentOffset);

    // Extension methods of namespaces not imported yet (`list.ToImmutableArray` without `using System.Collections.Immutable`),
    // one item per name and namespace, after what is in scope. A name in scope already is not offered again.
    private static IEnumerable<ICompletionItem> ImportableExtensionItems(Compilation compilation, ITypeSymbol receiver, List<ISymbol> members)
    {
        var visibleNames = members.Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        var visibleTypes = members.OfType<IMethodSymbol>()
            .Select(m => m.ReducedFrom?.ContainingType)
            .OfType<INamedTypeSymbol>()
            .ToHashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        return ImportableExtensionMethods.Find(compilation, receiver, visibleTypes)
            .Where(method => !visibleNames.Contains(method.Name))
            .GroupBy(method => (method.Name, Namespace: method.ContainingNamespace.ToDisplayString()))
            .Select(group =>
            {
                const int rank = 3; // after the members in scope, as an importable type is after the types in scope
                var item = (SimpleCompletionItem)BuildExtensionMethodItem(group.First(), receiver);
                return (ICompletionItem)(item with
                {
                    SortText = $"{rank}{item.DisplayText}",
                    Priority = ScopeRankPriority(rank),
                    UsingsToAdd = [group.Key.Namespace],
                    Detail = group.Key.Namespace,
                    OverloadCount = group.Count(),
                    Source = CompletionSourceKind.ImportableType,
                });
            });
    }

    public SimpleCompletionList? Provide(CompletionRequest request)
    {
        var pos = request.Offset;
        if (!(request.IsDotInsertion || request.Trigger.Kind == CompletionTriggerKind.Invoked) || pos <= 0) return null;

        var model = request.Model;
        var token = request.Root.FindToken(pos - 1);
        // Only the dot or the member's identifier requests its receiver. A later link in
        // a fluent chain can enclose this token even when it belongs to an argument or lambda.
        var access = token.Parent is SimpleNameSyntax memberName && memberName.Identifier == token
            ? memberName.Parent
            : token.Parent;
        var memberAccess = access as MemberAccessExpressionSyntax;
        var memberBinding = access as MemberBindingExpressionSyntax;
        var conditional = memberBinding?.Ancestors().OfType<ConditionalAccessExpressionSyntax>()
            .FirstOrDefault(node => node.WhenNotNull.Span.Contains(memberBinding.Span));
        var qualifier = memberAccess?.Expression ?? conditional?.Expression;

        // A dot at the end of a line can absorb the next declaration's type, so Roslyn
        // parses "Util.\nvar command" as a local declaration with type "Util.var".
        if (qualifier is null && token.Parent is QualifiedNameSyntax { Parent: VariableDeclarationSyntax } name &&
            name.DotToken == token && token.Span.End == pos &&
            token.TrailingTrivia.Any(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)) &&
            model.GetSymbolInfo(name).Symbol is null)
        {
            qualifier = name.Left;
        }

        if (qualifier != null)
        {
            var qualifierSymbol = model.GetSymbolInfo(qualifier).Symbol;

            // "System.": a namespace has no type for GetTypeInfo; its namespaces and types are listed.
            if (qualifierSymbol is INamespaceSymbol containingNamespace)
            {
                var namespaceItems = GroupByDisplayText(model.LookupNamespacesAndTypes(pos, container: containingNamespace)
                        .Select(s => ToItem(s, currentType: null))
                        .Where(i => i != null)
                        .Cast<ICompletionItem>())
                    .OrderBy(i => i.SortText, StringComparer.Ordinal)
                    .ToList();
                return new SimpleCompletionList(namespaceItems, CompletionContextKind.NamespaceMember);
            }

            // "DateTime." names the type itself (static members); "d." is a value (instance
            // members). Only GetSymbolInfo tells them apart.
            var isStaticQualifier = qualifierSymbol is INamedTypeSymbol;
            ITypeSymbol? type;
            if (isStaticQualifier)
            {
                type = (ITypeSymbol)qualifierSymbol!;
            }
            else
            {
                var typeInfo = model.GetTypeInfo(qualifier);
                type = typeInfo.Type ?? typeInfo.ConvertedType;
            }

            if (type is { TypeKind: not TypeKind.Error })
            {
                var generatedApiRoot = IsGeneratedApiRoot(qualifier);
                var beforeCaret = request.BeforeCaret;
                var memberPrefix = generatedApiRoot ? beforeCaret[(beforeCaret.LastIndexOf('.') + 1)..] : "";
                // LookupSymbols(container: type) returns static and instance members alike.
                // Extension methods only apply to an instance.
                var members = model.LookupSymbols(pos, container: type, includeReducedExtensionMethods: !isStaticQualifier)
                    .Where(s => MatchesQualifierStaticness(s, isStaticQualifier))
                    .ToList();
                var memberItems = GroupByDisplayText(members
                        .Select(s => ToItem(s, currentType: type))
                        .Where(i => i != null)
                        .Cast<ICompletionItem>())
                    .Where(i => !generatedApiRoot || i.DisplayText.StartsWith(memberPrefix, StringComparison.OrdinalIgnoreCase))
                    .Select(i => generatedApiRoot ? PromoteGeneratedApiItem(i) : i)
                    .Concat(isStaticQualifier || generatedApiRoot ? [] : ImportableExtensionItems(model.Compilation, type, members))
                    .Concat(isStaticQualifier || generatedApiRoot || memberAccess is null ? [] : PostfixTemplates.For(model, qualifier, type,
                        request.Position - GetIdentifierPrefix(request.Code, request.Position).Length - UserOffsetOf(qualifier.SpanStart, request)))
                    .OrderBy(i => i.SortText, StringComparer.Ordinal)
                    .ToList();
                var kind = generatedApiRoot ? CompletionContextKind.GeneratedApiMember
                    : isStaticQualifier ? CompletionContextKind.StaticMember
                    : CompletionContextKind.InstanceMember;
                return new SimpleCompletionList(memberItems, kind);
            }

            // An unresolved receiver has no members. Stop even for Ctrl+Space on its member name.
            return new SimpleCompletionList([], CompletionContextKind.None);
        }

        // A typed '.' with nothing to complete has nothing to fall back to; an explicit invoke
        // elsewhere goes on to the general list.
        return request.IsDotInsertion || request.BeforeCaret.EndsWith('.')
            ? new SimpleCompletionList([], CompletionContextKind.None)
            : null;
    }
}
