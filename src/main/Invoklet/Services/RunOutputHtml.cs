using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using Invoklet.Contracts.Models;
using Invoklet.UserControls.Models;

namespace Invoklet.Services;

/// <summary>The HTML blocks a run writes to its tab's results.</summary>
internal static partial class RunOutputHtml
{
    public static string Error(string text) => $"\n<div class=\"error\">{HttpUtility.HtmlEncode(text)}</div>";

    /// <summary>An error message that keeps its lines (what failed, why, where).</summary>
    public static string MultilineError(string text) =>
        $"\n<div class=\"error\">{HttpUtility.HtmlEncode(text).Replace("\n", "<br>")}</div>";

    public static string StackTrace(string stackTrace) => $"\n<pre class=\"stacktrace\">{HttpUtility.HtmlEncode(stackTrace)}</pre>";

    /// <summary>A line the script wrote; null for what the results don't show.</summary>
    public static string? Line(string data, OutputKind kind) => kind switch
    {
        OutputKind.StandardError or OutputKind.StandardErrorPartial => Error(data),
        // The compiler's warnings are the editor's to show (they are underlined in the code): in the results they only pushed the
        // script's own output down. The command line still writes them, to its standard error.
        OutputKind.Diagnostic => null,
        _ => $"\n<div class=\"out\">{HttpUtility.HtmlEncode(data)}</div>",
    };

    /// <summary>
    /// Adds a Dump's HTML (base64). A DumpContainer re-emits the same data-dp-id on every update: its block is replaced in
    /// place instead of appended again, <paramref name="dumpBlocks"/> keeping each container's block as it now stands.
    /// </summary>
    public static void AppendDump(OutputHtmlViewModel output, Dictionary<string, string> dumpBlocks, string base64)
    {
        try
        {
            var html = Encoding.UTF8.GetString(Convert.FromBase64String(base64.Trim()));
            var wrapped = $"\n<div class=\"dp-dump\">{html}</div>";

            var idMatch = DumpContainerId().Match(html);
            if (idMatch.Success)
            {
                var id = idMatch.Groups[1].Value;
                var retained = dumpBlocks.TryGetValue(id, out var previous)
                    ? output.Replace(previous, wrapped)
                    : output.Append(wrapped);
                if (retained) dumpBlocks[id] = wrapped;
            }
            else
            {
                output.Append(wrapped);
            }
        }
        catch
        {
            output.Append(Error(base64));
        }
    }

    [GeneratedRegex("data-dp-id=\"([a-f0-9]+)\"")]
    private static partial Regex DumpContainerId();
}
