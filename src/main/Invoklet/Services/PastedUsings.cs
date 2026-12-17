using System.Text.RegularExpressions;
using Invoklet.Format.MdRun;

namespace Invoklet.Services;

/// <summary>
/// The namespace imports that pasted code starts with. A .inv script keeps its namespaces in the front matter, so
/// the tab moves them there instead of leaving <c>using</c> lines in the code, where C# only allows them on top.
/// </summary>
internal static partial class PastedUsings
{
    /// <summary>
    /// The namespaces imported by the lines <paramref name="text"/> starts with, and the length of those lines with
    /// the blank lines among and after them. Only plain imports count: <c>using static</c>, aliases and anything else
    /// end the run and stay in the code.
    /// </summary>
    public static (IReadOnlyList<string> Namespaces, int Length) Leading(string text, MdRunLanguage language)
    {
        var import = language switch
        {
            MdRunLanguage.CSharp => CSharpUsing(),
            MdRunLanguage.Vb => VbImports(),
            _ => null,
        };
        var namespaces = new List<string>();
        var length = 0;
        if (import is null) return (namespaces, length);

        for (var start = 0; start < text.Length;)
        {
            var newline = text.IndexOf('\n', start);
            var end = newline < 0 ? text.Length : newline + 1;
            var line = text[start..end].Trim();
            if (line.Length != 0)
            {
                if (import.Match(line) is not { Success: true } match) break;
                var name = match.Groups["name"].Value;
                if (!namespaces.Contains(name, StringComparer.Ordinal)) namespaces.Add(name);
            }
            start = end;
            if (namespaces.Count != 0) length = end;
        }
        return (namespaces, length);
    }

    [GeneratedRegex(@"^(?:global\s+)?using\s+(?<name>@?[\p{L}_][\p{L}\p{N}_]*(?:\.@?[\p{L}_][\p{L}\p{N}_]*)*)\s*;$")]
    private static partial Regex CSharpUsing();

    [GeneratedRegex(@"^Imports\s+(?<name>[\p{L}_][\p{L}\p{N}_]*(?:\.[\p{L}_][\p{L}\p{N}_]*)*)$", RegexOptions.IgnoreCase)]
    private static partial Regex VbImports();
}
