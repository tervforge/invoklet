using System.Text.Json;
using Invoklet.Format.MdRun;

namespace Invoklet.Services;

/// <summary>Telling a real edit of a script's header apart, and the header edits a tab makes itself.</summary>
internal static class FrontMatterEdits
{
    /// <summary>
    /// Everything of the header a save would write, as one comparable string ("" for no header): two headers with the
    /// same fingerprint save the same, whatever order their packages were added in.
    /// </summary>
    public static string Fingerprint(MdRunFrontMatter? frontMatter)
    {
        if (frontMatter is not { } fm) return "";
        return JsonSerializer.Serialize(new
        {
            fm.Version,
            fm.Language,
            fm.TargetSdk,
            fm.Kind,
            Packages = fm.Packages.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray(),
            fm.References,
            fm.Namespaces,
            fm.Arguments,
            fm.ArgumentSets,
            fm.SelectedArgumentSet,
            fm.AllowUnsafe,
            fm.Connections,
            fm.UnknownEntries,
        });
    }

    /// <summary>Adds the namespaces the header doesn't import yet; false when it already had them all.</summary>
    public static bool AddNamespaces(MdRunFrontMatter frontMatter, IEnumerable<string> namespaces)
    {
        var imported = frontMatter.Namespaces ??= [];
        var added = false;
        foreach (var ns in namespaces)
        {
            if (imported.Contains(ns)) continue;
            imported.Add(ns);
            added = true;
        }
        return added;
    }
}
