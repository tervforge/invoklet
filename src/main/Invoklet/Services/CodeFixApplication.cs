using Invoklet.Avalonia.CodeTextEditor;
using Invoklet.Contracts.IntelliSense;

namespace Invoklet.Services;

/// <summary>What a lightbulb fix does to a script once it is worked out.</summary>
internal static class CodeFixApplication
{
    public static FixAllScope ToContract(CodeFixAllScope scope) => scope switch
    {
        CodeFixAllScope.ContainingMember => FixAllScope.ContainingMember,
        CodeFixAllScope.ContainingType => FixAllScope.ContainingType,
        _ => FixAllScope.Document,
    };

    /// <summary>Why <paramref name="action"/> is not applied, as a status and whether it was only cancelled; null when it is applied.</summary>
    public static (string Status, bool Cancelled)? Refusal(string action, bool stale, IMaterializedFix? fix) =>
        stale ? ($"{action} cancelled because the script or its context changed. Try again.", true)
        : fix is null ? ($"{action} could not be applied. Reopen the lightbulb menu to try again.", false)
        : null;

    /// <summary>
    /// The script's text after the fix. Usings go to the header's <c>namespaces:</c> list, not the visible script, except
    /// for a plain script with no header to route them to, where they're folded into the text.
    /// </summary>
    public static string NewCode(IMaterializedFix fix, bool hasHeader) =>
        hasHeader ? fix.NewCode : PrependUsings(fix.UsingsToAdd, fix.NewCode);

    /// <summary>The usings written at the top of <paramref name="code"/>.</summary>
    public static string PrependUsings(IReadOnlyList<string> usings, string code) =>
        usings.Count == 0 ? code : string.Concat(usings.Select(u => $"using {u};\n")) + code;
}
