using System.Reflection;
using Invoklet.Format.MdRun;

namespace Invoklet.Services.Examples;

/// <summary>A sample script shipped inside the application (the repository's samples/**/*.inv, embedded resources).</summary>
/// <param name="Id">Its file name, e.g. "quick-start.inv" — one open tab per example; unique across folders.</param>
/// <param name="Title">The document's first Markdown heading, else a name made from the file name.</param>
/// <param name="Text">The whole .inv document, front matter and Markdown included.</param>
/// <param name="Folder">Its folder under samples, e.g. "csharp/getting-started"; empty at the top.</param>
public sealed record ExampleScript(string Id, string Title, string Text, MdRunLanguage Language, MdRunKind Kind, string Folder = "")
{
    /// <summary>
    /// The folder's name as the Samples tree shows it: "getting-started" → "Getting started", "csharp-15" → "C# 15",
    /// "vb" → "Visual Basic"; a path titles each folder: "csharp/getting-started" → "C# / Getting started".
    /// </summary>
    public static string FolderTitle(string folder) =>
        string.Join(" / ", folder.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(SegmentTitle));

    private static string SegmentTitle(string segment)
    {
        if (segment == "vb") return "Visual Basic";
        var name = segment.Replace('-', ' ').Replace("csharp", "C#", StringComparison.Ordinal);
        return char.ToUpperInvariant(name[0]) + name[1..];
    }
}

/// <summary>
/// The examples of the Examples panel. They are the user guide's sample scripts, bundled with the
/// application (no download, nothing read from disk) and only ever opened as untitled copies, so the
/// originals cannot change. A missing or unreadable resource leaves it out.
/// </summary>
public static class ExampleScripts
{
    private const string ResourcePrefix = "Invoklet.Examples.";

    // The Samples order, folders included: C# then Visual Basic, each from a first script to the
    // debugger. Anything not listed follows, by path.
    private static readonly string[] Order =
    [
        "csharp/getting-started/quick-start.inv", "csharp/getting-started/expression-kind.inv",
        "csharp/getting-started/program-kind.inv",
        "csharp/output/products-overview.inv", "csharp/output/live-output.inv", "csharp/output/formatted-code.inv",
        "csharp/debugging/debugging-loop.inv",
        "csharp/csharp-9/records-and-patterns.inv", "csharp/csharp-10/record-structs-and-property-patterns.inv",
        "csharp/csharp-11/raw-strings-and-list-patterns.inv", "csharp/csharp-11/required-members-and-generic-math.inv",
        "csharp/csharp-12/primary-constructors-and-collections.inv", "csharp/csharp-13/params-collections-and-lock.inv",
        "csharp/csharp-14/extension-members-and-field.inv",
        "csharp/csharp-15/unions.inv", "csharp/csharp-15/closed-hierarchies.inv", "csharp/csharp-15/more-csharp-15.inv",
        "vb/getting-started/vb-quick-start.inv", "vb/getting-started/vb-program-kind.inv",
    ];

    private static readonly Lazy<IReadOnlyList<ExampleScript>> Loaded = new(() => Load(typeof(ExampleScripts).Assembly));

    public static IReadOnlyList<ExampleScript> All => Loaded.Value;

    internal static IReadOnlyList<ExampleScript> Load(Assembly assembly)
    {
        // The build keeps a subfolder in the name with the platform's separator, '/' or a backslash.
        var names = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".inv", StringComparison.Ordinal))
            .Select(n => (Resource: n, Path: n[ResourcePrefix.Length..].Replace('\\', '/')))
            .OrderBy(n => Array.IndexOf(Order, n.Path) is var i and >= 0 ? i : int.MaxValue)
            .ThenBy(n => n.Path, StringComparer.Ordinal);

        var result = new List<ExampleScript>();
        foreach (var (resource, path) in names)
        {
            var slash = path.LastIndexOf('/');
            var id = path[(slash + 1)..];
            var folder = slash < 0 ? "" : path[..slash];
            if (result.Any(e => e.Id == id)) continue; // ids identify tabs: the first of a name wins
            try
            {
                using var stream = assembly.GetManifestResourceStream(resource);
                if (stream is null) continue;
                using var reader = new StreamReader(stream);
                var text = reader.ReadToEnd();
                if (MdRunParser.TryParse(text) is not { } document) continue; // not a valid script: left out
                result.Add(new ExampleScript(id, TitleOf(text, id), text,
                    document.FrontMatter.Language, document.FrontMatter.Kind, folder));
            }
            catch (IOException)
            {
                // unreadable: left out
            }
        }
        return result;
    }

    // "# Quick start" → "Quick start"; without a heading, "quick-start.inv" → "Quick start".
    internal static string TitleOf(string text, string id)
    {
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.TrimEnd('\r');
            if (trimmed.StartsWith("# ", StringComparison.Ordinal) && trimmed.Length > 2)
                return trimmed[2..].Trim();
        }
        var name = Path.GetFileNameWithoutExtension(id).Replace('-', ' ');
        return name.Length == 0 ? id : char.ToUpperInvariant(name[0]) + name[1..];
    }
}
