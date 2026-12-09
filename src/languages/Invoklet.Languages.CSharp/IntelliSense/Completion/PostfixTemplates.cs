using Invoklet.Contracts.IntelliSense;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Invoklet.Languages.CSharp.IntelliSense.Completion;

/// <summary>Postfix templates, as Rider has them: after <c>expr.</c> the list also offers <c>if</c>, <c>foreach</c>, <c>var</c>
/// and the like, which wrap the expression already written (<c>items.foreach</c> becomes <c>foreach (var item in items)</c>).
/// Each fits the expression's type; the ones that make a statement only where the expression starts one.</summary>
internal static class PostfixTemplates
{
    private sealed record Template(string Name, bool Statement, Func<ITypeSymbol, Compilation, bool> Fits, Func<string, string> Expand);

    private static readonly Template[] _templates =
    [
        new("var", true, (_, _) => true, e => $"var ${{1:value}} = {e};${{0}}"),
        new("if", true, IsBool, e => $"if ({e})\n{{\n\t${{0}}\n}}"),
        new("else", true, IsBool, e => $"if (!({e}))\n{{\n\t${{0}}\n}}"),
        new("while", true, IsBool, e => $"while ({e})\n{{\n\t${{0}}\n}}"),
        new("not", false, IsBool, e => $"!({e})${{0}}"),
        new("notnull", true, CanBeNull, e => $"if ({e} is not null)\n{{\n\t${{0}}\n}}"),
        new("null", true, CanBeNull, e => $"if ({e} is null)\n{{\n\t${{0}}\n}}"),
        new("foreach", true, IsEnumerable, e => $"foreach (var ${{1:item}} in {e})\n{{\n\t${{0}}\n}}"),
        new("for", true, IsInt, e => $"for (var i = 0; i < {e}; i++)\n{{\n\t${{0}}\n}}"),
        new("return", true, (_, _) => true, e => $"return {e};${{0}}"),
        new("switch", true, (_, _) => true, e => $"switch ({e})\n{{\n\t${{0}}\n}}"),
        new("await", false, IsAwaitable, e => $"await {e}${{0}}"),
        new("throw", true, IsException, e => $"throw {e};${{0}}"),
        new("using", true, IsDisposable, e => $"using (${{1:var resource}} = {e})\n{{\n\t${{0}}\n}}"),
    ];

    /// <param name="expression">What precedes the dot.</param>
    /// <param name="replaceBefore">How far before the completed word the expression starts in the user's code.</param>
    internal static IEnumerable<ICompletionItem> For(SemanticModel model, ExpressionSyntax expression, ITypeSymbol type, int replaceBefore)
    {
        if (type.SpecialType == SpecialType.System_Void) yield break;
        var text = expression.ToString();
        if (text.Contains("${", StringComparison.Ordinal) || text.Contains('\n')) yield break;
        var startsStatement = StartsStatement(expression);
        foreach (var template in _templates)
        {
            if (template.Statement && !startsStatement || !template.Fits(type, model.Compilation)) continue;
            var expansion = template.Expand(text);
            yield return new SimpleCompletionItem(template.Name, CompletionItemKind.Snippet,
                [new DisplayTextSegment(Preview(expansion), SemanticTokenKind.None)], Summary: null,
                SortText: $"9{template.Name}", Priority: 0.3, UsingsToAdd: [], Detail: "postfix",
                InsertTemplate: expansion, Source: CompletionSourceKind.Template, ReplaceBefore: replaceBefore);
        }
    }

    // The expression is the first thing on its line: an unfinished `items.` joins the next line into one expression, so the
    // syntax tree cannot say whether a statement begins here.
    private static bool StartsStatement(ExpressionSyntax expression)
    {
        var first = expression.GetFirstToken();
        var previous = first.GetPreviousToken();
        return previous == default || previous.GetLocation().GetLineSpan().EndLinePosition.Line < first.GetLocation().GetLineSpan().StartLinePosition.Line;
    }

    private static string Preview(string template) =>
        System.Text.RegularExpressions.Regex.Replace(template, @"\$\{\d+(?::([^}]*))?\}", m => m.Groups[1].Value).Replace("\n", " ").Replace("\t", "");

    private static bool IsBool(ITypeSymbol type, Compilation _) => type.SpecialType == SpecialType.System_Boolean;

    private static bool IsInt(ITypeSymbol type, Compilation _) => type.SpecialType == SpecialType.System_Int32;

    private static bool CanBeNull(ITypeSymbol type, Compilation _) =>
        type.IsReferenceType || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    private static bool IsEnumerable(ITypeSymbol type, Compilation compilation) =>
        type is IArrayTypeSymbol || type.SpecialType == SpecialType.System_String
        || type.AllInterfaces.Append(type as INamedTypeSymbol).Any(i => i?.OriginalDefinition.SpecialType
            is SpecialType.System_Collections_IEnumerable or SpecialType.System_Collections_Generic_IEnumerable_T);

    private static bool IsAwaitable(ITypeSymbol type, Compilation compilation) =>
        type.GetMembers("GetAwaiter").OfType<IMethodSymbol>().Any(m => m.Parameters.Length == 0)
        || type.BaseType is { } baseType && IsAwaitable(baseType, compilation);

    private static bool IsException(ITypeSymbol type, Compilation compilation) =>
        compilation.GetTypeByMetadataName("System.Exception") is { } exception
        && compilation.ClassifyCommonConversion(type, exception).IsImplicit;

    private static bool IsDisposable(ITypeSymbol type, Compilation compilation) =>
        compilation.GetTypeByMetadataName("System.IDisposable") is { } disposable
        && compilation.ClassifyCommonConversion(type, disposable).IsImplicit;
}
