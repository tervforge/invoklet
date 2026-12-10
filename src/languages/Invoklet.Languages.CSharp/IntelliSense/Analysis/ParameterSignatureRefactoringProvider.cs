using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;

namespace Invoklet.Languages.CSharp.IntelliSense.Analysis;

/// <summary>
/// Change signature without a dialog: on a parameter of a method, constructor or local function, move it one place left
/// or right, or remove it, and change every call in the script to match. Roslyn's own Change signature asks a host
/// dialog for the new order, which a script editor does not have.
/// </summary>
/// <remarks>
/// Only for a signature the script owns alone: not an override, a virtual or abstract member, an interface member or
/// its implementation, a partial or an extension method. A parameter moves only past one of the same kind (both
/// optional or both required, neither <c>params</c>). Calls keep their named arguments; a positional argument whose
/// parameter moved past a named or omitted one becomes named. A method group passed as a delegate is left as it is,
/// so the compiler shows where it no longer fits.
/// </remarks>
internal sealed class ParameterSignatureRefactoringProvider : CodeRefactoringProvider
{
    public override async Task ComputeRefactoringsAsync(CodeRefactoringContext context)
    {
        var (document, span, ct) = (context.Document, context.Span, context.CancellationToken);
        var root = await document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
        if (root?.FindToken(span.Start).Parent?.FirstAncestorOrSelf<ParameterSyntax>() is not { Parent: ParameterListSyntax list } parameter
            || list.Parent is not (MethodDeclarationSyntax or ConstructorDeclarationSyntax or LocalFunctionStatementSyntax))
            return;
        var model = await document.GetSemanticModelAsync(ct).ConfigureAwait(false);
        if (model?.GetDeclaredSymbol(parameter, ct) is not { ContainingSymbol: IMethodSymbol method } symbol || !IsOwnedAlone(method))
            return;

        var index = symbol.Ordinal;
        var name = symbol.Name;
        var parameters = method.Parameters;
        if (index > 0 && CanSwap(parameters[index - 1], parameters[index]))
            Register($"Move parameter '{name}' left", index - 1, Change.Swap);
        if (index < parameters.Length - 1 && CanSwap(parameters[index], parameters[index + 1]))
            Register($"Move parameter '{name}' right", index, Change.Swap);
        Register($"Remove parameter '{name}'", index, Change.Remove);

        void Register(string title, int at, Change change) => context.RegisterRefactoring(CodeAction.Create(title,
            token => ApplyAsync(document, method, at, change, token), equivalenceKey: title));
    }

    private enum Change { Swap, Remove }

    private static bool IsOwnedAlone(IMethodSymbol method)
        => !method.IsOverride && !method.IsVirtual && !method.IsAbstract && !method.IsExtensionMethod
           && method.PartialDefinitionPart is null && method.PartialImplementationPart is null
           && method.ExplicitInterfaceImplementations.IsEmpty
           && method.ContainingType is { } type && type.TypeKind != TypeKind.Interface
           && !type.AllInterfaces.SelectMany(i => i.GetMembers())
               .Any(member => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(member), method));

    private static bool CanSwap(IParameterSymbol left, IParameterSymbol right)
        => !left.IsParams && !right.IsParams && left.IsOptional == right.IsOptional;

    // Swap: parameter `at` and the one after it trade places. Remove: parameter `at` goes.
    private static async Task<Document> ApplyAsync(Document document, IMethodSymbol method, int at, Change change, CancellationToken ct)
    {
        var root = await document.GetSyntaxRootAsync(ct).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(ct).ConfigureAwait(false);
        if (root is null || model is null) return document;

        var editor = new SyntaxEditor(root, document.Project.Solution.Services);
        var names = method.Parameters.Select(p => p.Name).ToArray();
        var paramsIndex = method.Parameters.Length > 0 && method.Parameters[^1].IsParams ? method.Parameters.Length - 1 : -1;

        foreach (var reference in method.DeclaringSyntaxReferences)
        {
            if (reference.SyntaxTree != root.SyntaxTree) continue;
            var declaration = reference.GetSyntax(ct);
            var parameterList = declaration switch
            {
                BaseMethodDeclarationSyntax m => m.ParameterList,
                LocalFunctionStatementSyntax f => f.ParameterList,
                _ => null,
            };
            if (parameterList is not null)
                editor.ReplaceNode(parameterList, (current, _) =>
                {
                    var list = (ParameterListSyntax)current;
                    return list.WithParameters(change == Change.Swap ? Swapped(list.Parameters, at) : list.Parameters.RemoveAt(at));
                });
        }

        foreach (var node in root.DescendantNodes())
        {
            var arguments = node switch
            {
                InvocationExpressionSyntax n => n.ArgumentList,
                BaseObjectCreationExpressionSyntax n => n.ArgumentList,
                ConstructorInitializerSyntax n => n.ArgumentList,
                PrimaryConstructorBaseTypeSyntax n => n.ArgumentList,
                _ => null,
            };
            if (arguments is null || !Calls(model.GetSymbolInfo(node, ct), method)) continue;
            editor.ReplaceNode(arguments, (current, _) => Rewrite((BaseArgumentListSyntax)current, names, paramsIndex, at, change));
        }

        return document.WithSyntaxRoot(editor.GetChangedRoot());
    }

    private static bool Calls(SymbolInfo info, IMethodSymbol method)
        => (info.Symbol is { } symbol ? [symbol] : info.CandidateSymbols)
            .Any(s => SymbolEqualityComparer.Default.Equals(s.OriginalDefinition, method.OriginalDefinition));

    private static BaseArgumentListSyntax Rewrite(BaseArgumentListSyntax list, string[] names, int paramsIndex, int at, Change change)
    {
        var arguments = list.Arguments;
        // The parameter each argument is for: by name, or by position (every value of an expanded params array is for it).
        int ParameterOf(int i) => arguments[i].NameColon is { } nameColon
            ? Array.IndexOf(names, nameColon.Name.Identifier.ValueText)
            : paramsIndex >= 0 && i >= paramsIndex ? paramsIndex : i;

        if (change == Change.Remove)
        {
            for (var i = arguments.Count - 1; i >= 0; i--)
                if (ParameterOf(i) == at) arguments = arguments.RemoveAt(i);
            return list.WithArguments(arguments);
        }

        var left = -1;
        var right = -1;
        for (var i = 0; i < arguments.Count; i++)
        {
            if (ParameterOf(i) == at) left = i;
            else if (ParameterOf(i) == at + 1) right = i;
        }
        if (left == at && right == at + 1 && arguments[left].NameColon is null && arguments[right].NameColon is null)
            return list.WithArguments(Swapped(arguments, at));

        // A positional argument would now land on the other parameter: name it instead.
        if (left >= 0 && arguments[left].NameColon is null) arguments = arguments.Replace(arguments[left], Named(arguments[left], names[at]));
        if (right >= 0 && arguments[right].NameColon is null) arguments = arguments.Replace(arguments[right], Named(arguments[right], names[at + 1]));
        return list.WithArguments(arguments);
    }

    private static ArgumentSyntax Named(ArgumentSyntax argument, string name)
        => argument.WithoutLeadingTrivia()
            .WithNameColon(SyntaxFactory.NameColon(SyntaxFactory.IdentifierName(name)).WithTrailingTrivia(SyntaxFactory.Space))
            .WithLeadingTrivia(argument.GetLeadingTrivia());

    // Items `at` and `at + 1` trade places; each place keeps its own trivia, so line breaks and indentation stay put.
    private static SeparatedSyntaxList<T> Swapped<T>(SeparatedSyntaxList<T> list, int at) where T : SyntaxNode
    {
        var nodes = list.ToList();
        var (first, second) = (nodes[at], nodes[at + 1]);
        nodes[at] = second.WithLeadingTrivia(first.GetLeadingTrivia()).WithTrailingTrivia(first.GetTrailingTrivia());
        nodes[at + 1] = first.WithLeadingTrivia(second.GetLeadingTrivia()).WithTrailingTrivia(second.GetTrailingTrivia());
        return SyntaxFactory.SeparatedList(nodes, list.GetSeparators());
    }
}
