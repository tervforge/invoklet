namespace Invoklet.Sandbox;

/// <summary>Follows the symbolic links and junctions in a path, so a policy names the folder a sandbox really has to
/// open (on macOS <c>/var</c> is <c>/private/var</c>).</summary>
internal interface ILinkResolver
{
    /// <summary><paramref name="fullPath"/> with each link in it replaced by its final target. A part that does not exist
    /// is kept as it is.</summary>
    /// <exception cref="SandboxPolicyException">The path goes through a loop of links or too many of them.</exception>
    string Resolve(string fullPath);
}

/// <inheritdoc />
internal sealed class FileSystemLinkResolver : ILinkResolver
{
    // The limit Linux puts on links in one path (MAXSYMLINKS); macOS allows 32.
    private const int MaxLinks = 40;

    public string Resolve(string fullPath) => Resolve(fullPath, 0);

    private static string Resolve(string path, int linksFollowed)
    {
        var root = Path.GetPathRoot(path) ?? "";
        var parts = path[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        var current = root;
        for (int i = 0; i < parts.Length; i++)
        {
            var next = Path.Join(current, parts[i]);
            if (LinkTargetOf(next) is { } target)
            {
                if (linksFollowed == MaxLinks)
                    throw new SandboxPolicyException(
                        $"The sandbox path \"{path}\" goes through more than {MaxLinks} links, or through a loop of them.");
                // A relative target is relative to the folder that holds the link.
                var resolved = Path.GetFullPath(target, current);
                var rest = string.Join(Path.DirectorySeparatorChar, parts[(i + 1)..]);
                return Resolve(rest.Length == 0 ? resolved : Path.Join(resolved, rest), linksFollowed + 1);
            }
            current = next;
        }
        return current;
    }

    private static string? LinkTargetOf(string path)
    {
        try
        {
            if (!File.Exists(path) && !Directory.Exists(path) && !IsBrokenLink(path))
                return null;
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ? new FileInfo(path).LinkTarget : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    // File.Exists and Directory.Exists follow a link, so a link to nothing looks missing; its own entry is still there.
    private static bool IsBrokenLink(string path) => new FileInfo(path).LinkTarget is not null;
}
