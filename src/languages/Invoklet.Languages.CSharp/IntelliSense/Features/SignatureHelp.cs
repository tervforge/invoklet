using System.Collections.Immutable;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Languages.CSharp.IntelliSense.ScriptDocument;
using Invoklet.Languages.CSharp.IntelliSense.Syntax;
using Invoklet.Languages.DotnetCommon;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Extensions.Logging;

namespace Invoklet.Languages.CSharp.IntelliSense.Features;

/// <summary>The parameter hints of a call: which overloads fit the arguments written so far and which parameter the caret is on.</summary>
internal sealed class SignatureHelp(Func<string, Microsoft.CodeAnalysis.Document> syncDocument, ScriptDocumentLayout layout, ILogger logger)
{
    private readonly Func<string, Microsoft.CodeAnalysis.Document> _syncDocument = syncDocument;
    private readonly ScriptDocumentLayout _layout = layout;
    private readonly ILogger _logger = logger;

    internal Task<ISignatureHelpResult?> GetSignatureHelpAsync(
        string code, int position, char? triggerCharacter = null, CancellationToken ct = default)
        => RoslynMessageCulture.RunAsync(async () => (ISignatureHelpResult?)await TryGetSignatureHelpAsync(code, position, ct), ct);

    private async Task<ISignatureHelpResult?> TryGetSignatureHelpAsync(string code, int position, CancellationToken ct)
    {
        try
        {
            var document = _syncDocument(code);
            var model = await document.GetSemanticModelAsync(ct);
            if (model == null) return null;

            var root = await document.GetSyntaxRootAsync(ct);
            if (root == null) return null;

            var pos = _layout.ToDocumentOffset(code, position);
            if (SourcePositions.IsInsideComment(root, pos) || SourcePositions.IsInsideStringOrCharLiteral(root, pos)) return null;

            var node = root.FindNode(new TextSpan(Math.Max(0, pos - 1), 1), getInnermostNodeForTie: true);
            if (TypeArgumentHelp(model, node, pos) is { } typeArguments) return typeArguments;

            // The innermost call whose parentheses (or an indexer's brackets) the caret is between: in `Outer(new Inner(|` that
            // is Inner, and once Inner's `)` is typed, Outer again. "new Foo(" (and the target-typed
            // `new(`), `base(`, `this(` and an attribute behave like a method call.
            var call = node.AncestorsAndSelf().Select(CallArguments.Of).FirstOrDefault(c => c is not null && c.Contains(pos));
            if (call is null) return null;

            var argIndex = call.IndexAt(pos);
            var argCount = call.Arguments.Count;
            var isArgumentSlotEmpty = call.IsSlotEmpty(argIndex, pos);
            var argumentName = argIndex < argCount ? call.Arguments[argIndex].Name : null;

            IReadOnlyList<ISymbol> members = call.CallLike is ElementAccessExpressionSyntax elementAccess
                ? [.. model.GetIndexerGroup(elementAccess.Expression)]
                : [.. SourcePositions.GetCandidateMethods(model, call.CallLike)];

            if (members.Count == 0) return null;

            var items = members
                .Select(m => (ISignatureHelpItem)new SimpleSignatureHelpItem(m, ActiveParameter(ParametersOf(m), argIndex, argumentName)))
                .ToList();
            var selectedIndex = SelectBestOverloadIndex(members, call, argCount, argumentName, model);

            return new SimpleSignatureHelpResult(items, selectedIndex, argIndex, isArgumentSlotEmpty);
        }
        catch (OperationCanceledException) { throw; } // see the Completions catch above
        catch (Exception ex) { _logger.LogWarning(ex, "Signature help failed"); return null; }
    }

    // `List<|` or `Convert<int, |`: the type parameters of the generic types and methods of that name, the one at the caret marked.
    // Inside a call's parentheses within the brackets (`Foo<Bar(|>`) the call wins, being nearer.
    private static SimpleSignatureHelpResult? TypeArgumentHelp(SemanticModel model, SyntaxNode node, int pos)
    {
        var list = node.AncestorsAndSelf().TakeWhile(n => n is not (ArgumentListSyntax or BlockSyntax)).OfType<TypeArgumentListSyntax>()
            .FirstOrDefault(l => pos >= l.LessThanToken.Span.End && (l.GreaterThanToken.IsMissing || pos <= l.GreaterThanToken.SpanStart));
        SimpleNameSyntax name;
        int index;
        bool slotEmpty;
        if (list?.Parent is GenericNameSyntax generic)
        {
            name = generic;
            index = list.Arguments.GetSeparators().Count(separator => separator.SpanStart < pos);
            slotEmpty = index >= list.Arguments.Count || pos <= list.Arguments[index].SpanStart;
        }
        // An expression `Make<` with nothing after it yet parses as a comparison; it is a generic name only when one of that name exists.
        else if (node.AncestorsAndSelf().TakeWhile(n => n is not StatementSyntax).OfType<BinaryExpressionSyntax>()
                     .FirstOrDefault(b => b.IsKind(SyntaxKind.LessThanExpression) && pos >= b.OperatorToken.Span.End) is
                 { Left: var left } comparison
                 && (left as SimpleNameSyntax ?? (left as MemberAccessExpressionSyntax)?.Name) is { } leftName)
        {
            name = leftName;
            index = 0;
            slotEmpty = comparison.Right.IsMissing || pos <= comparison.Right.SpanStart;
        }
        else return null;

        // `Dictionary<` alone or `System.Collections.Generic.Dictionary<`, `items.Select<`.
        var receiver = name.Parent switch
        {
            QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
            MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
            _ => null,
        };
        var container = receiver is null ? null
            : model.GetSymbolInfo(receiver).Symbol as INamespaceOrTypeSymbol ?? model.GetTypeInfo(receiver).Type;
        if (receiver is not null && container is null) return null;

        var candidates = model.LookupSymbols(name.SpanStart, container, name.Identifier.ValueText, includeReducedExtensionMethods: true)
            .Where(s => TypeParametersOf(s).Length > 0)
            .OrderBy(s => TypeParametersOf(s).Length)
            .ToList();
        if (candidates.Count == 0) return null;

        var items = candidates
            .Select(s => (ISignatureHelpItem)SimpleSignatureHelpItem.ForTypeParameters(s, TypeParametersOf(s).ElementAtOrDefault(index)))
            .ToList();
        var selected = candidates.FindIndex(s => TypeParametersOf(s).Length > index);
        return new SimpleSignatureHelpResult(items, selected >= 0 ? selected : candidates.Count - 1, index, slotEmpty);
    }

    private static ImmutableArray<ITypeParameterSymbol> TypeParametersOf(ISymbol symbol) => symbol switch
    {
        INamedTypeSymbol type => type.TypeParameters,
        IMethodSymbol method => method.TypeParameters,
        _ => [],
    };

    // Picking the highlighted overload by argument COUNT alone means e.g.
    // Foo(1, "x") highlights Foo(int, int) over Foo(int, string) whenever the int-int overload sorts
    // first — the arg count matches either way, but only one of them actually type-checks. This is a
    // lightweight approximation of real overload resolution, not a reimplementation of it: it prefers
    // the first candidate where every already-typed argument has an implicit (or identity) conversion
    // to the corresponding parameter, and falls back to the pre-existing count-only match — unchanged
    // — for anything that approximation can't confidently call (params/named/optional arguments,
    // nothing typed yet, or no candidate type-checks perfectly).
    // A named argument is checked against the parameter of its name, and an overload without that
    // name doesn't fit.
    private static int SelectBestOverloadIndex(
        IReadOnlyList<ISymbol> members, CallArguments call, int argCount, string? argumentName, SemanticModel model)
    {
        var methods = members.Select(ParametersOf).ToList();
        var typeAware = methods.FindIndex(parameters =>
        {
            if (parameters.Length < argCount) return false;
            if (argumentName is not null && parameters.All(p => p.Name != argumentName)) return false;
            for (var i = 0; i < argCount; i++)
            {
                var argument = call.Arguments[i];
                var parameter = argument.Name is { } name
                    ? parameters.FirstOrDefault(p => p.Name == name)
                    : parameters[i];
                if (parameter == null) return false;
                var argType = model.GetTypeInfo(argument.Expression).ConvertedType;
                if (argType == null) continue; // couldn't infer (e.g. still typing) — don't penalize
                if (!model.Compilation.ClassifyConversion(argType, parameter.Type).IsImplicit)
                    return false;
            }
            return true;
        });
        if (typeAware >= 0) return typeAware;

        var arityOnly = methods.FindIndex(parameters => parameters.Length >= argCount
            && (argumentName is null || parameters.Any(p => p.Name == argumentName)));
        return arityOnly >= 0 ? arityOnly : methods.Count - 1;
    }

    // The parameter the argument at the caret goes to: the one it names, the one at its position,
    // or a `params` tail past the last.
    private static IParameterSymbol? ActiveParameter(ImmutableArray<IParameterSymbol> parameters, int argumentIndex, string? argumentName)
    {
        if (argumentName is not null) return parameters.FirstOrDefault(p => p.Name == argumentName);
        if (parameters.Length == 0) return null;
        if (argumentIndex < parameters.Length) return parameters[argumentIndex];
        var last = parameters[^1];
        return last.IsParams ? last : null;
    }

    // An indexer is a property with parameters; everything else here is a method or constructor.
    private static ImmutableArray<IParameterSymbol> ParametersOf(ISymbol member) => member switch
    {
        IPropertySymbol property => property.Parameters,
        IMethodSymbol method => method.Parameters,
        _ => [],
    };

    // The caret sitting inside the NAME of a fresh declaration (a method/class/
    // property/variable/parameter the user is currently naming, e.g. "void Mai|" or "private |") isn't
    // an expression position — LookupSymbols/GetSymbolInfo don't distinguish "referencing an existing
    // symbol" from "declaring a brand-new one", so without this guard the editor would happily offer
    // (and auto-commit on the very next keystroke) some unrelated in-scope symbol that merely shares a
    // prefix with the name being typed, clobbering it. Returning null here means IsCommitCharacter is
    // safe by construction — there's simply no completion window to close over the declared name.

    private sealed class SimpleSignatureHelpResult(
        IReadOnlyList<ISignatureHelpItem> items, int selectedIndex, int argumentIndex, bool isArgumentSlotEmpty)
        : ISignatureHelpResult
    {
        public IReadOnlyList<ISignatureHelpItem> Items => items;
        public int SelectedItemIndex => selectedIndex;
        public int ArgumentIndex => argumentIndex;
        public bool IsArgumentSlotEmpty => isArgumentSlotEmpty;
    }

    private sealed class SimpleSignatureHelpItem : ISignatureHelpItem
    {
        // activeParameter is bolded in the header, the way LINQPad/VS Code do.
        public SimpleSignatureHelpItem(ISymbol member, IParameterSymbol? activeParameter)
        {
            var parameters = ParametersOf(member);
            Signature = member.ToDisplayParts(SymbolFormats.Brief).ToSegments(activeParameter);
            Summary = XmlDocSummary.GetSummary(member);
            Parameters = parameters
                .Select(p => (ISignatureHelpParameter)new SimpleSignatureHelpParameter(p.Name,
                    p.ToDisplayParts(SymbolFormats.Brief).ToSegments(), XmlDocSummary.GetParameterSummary(member, p.Name)))
                .ToList();
            ActiveParameterIndex = activeParameter is null ? -1 : parameters.IndexOf(activeParameter);
        }

        private SimpleSignatureHelpItem(IReadOnlyList<DisplayTextSegment> signature, string? summary,
            IReadOnlyList<ISignatureHelpParameter> parameters, int activeParameterIndex)
        {
            Signature = signature;
            Summary = summary;
            Parameters = parameters;
            ActiveParameterIndex = activeParameterIndex;
        }

        public static SimpleSignatureHelpItem ForTypeParameters(ISymbol member, ITypeParameterSymbol? active)
        {
            var typeParameters = TypeParametersOf(member);
            return new SimpleSignatureHelpItem(
                member.ToDisplayParts(SymbolFormats.Brief).ToSegments(active),
                XmlDocSummary.GetSummary(member),
                [.. typeParameters.Select(t => (ISignatureHelpParameter)new SimpleSignatureHelpParameter(t.Name,
                    t.ToDisplayParts(SymbolFormats.Brief).ToSegments(), XmlDocSummary.GetTypeParameterSummary(member, t.Name)))],
                active is null ? -1 : typeParameters.IndexOf(active));
        }

        public IReadOnlyList<DisplayTextSegment> Signature { get; }
        public string? Summary { get; }
        public IReadOnlyList<ISignatureHelpParameter> Parameters { get; }
        public int ActiveParameterIndex { get; }
    }

    private sealed record SimpleSignatureHelpParameter(string Name, IReadOnlyList<DisplayTextSegment> Signature, string? Summary)
        : ISignatureHelpParameter;
}
