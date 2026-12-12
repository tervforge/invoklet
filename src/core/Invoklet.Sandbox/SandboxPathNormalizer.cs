namespace Invoklet.Sandbox;

/// <summary>Turns a path a caller gives a policy into the one form every sandbox compares and enforces.</summary>
internal interface ISandboxPathNormalizer
{
    /// <summary>Compares normalized paths as the current file system does: without case on Windows, with it elsewhere.</summary>
    StringComparer PathComparer { get; }

    /// <summary>The absolute path without <c>..</c>, a trailing separator or a Windows <c>\\?\</c> prefix, with links
    /// resolved where they exist.</summary>
    /// <exception cref="SandboxPolicyException">The path is empty, relative, or a root.</exception>
    string Normalize(string path);
}

/// <inheritdoc />
internal sealed class SandboxPathNormalizer(ILinkResolver links) : ISandboxPathNormalizer
{
    private const string ExtendedPrefix = @"\\?\";
    private const string ExtendedUncPrefix = @"\\?\UNC\";

    public StringComparer PathComparer { get; } =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new SandboxPolicyException("A sandbox path is empty; give a full path to a file or a folder.");
        if (path.Contains('\0'))
            throw new SandboxPolicyException($"The sandbox path \"{path.Replace('\0', '?')}\" has a null character in it.");

        var candidate = OperatingSystem.IsWindows() ? WithoutExtendedPrefix(path) : path;
        if (!Path.IsPathFullyQualified(candidate))
            throw new SandboxPolicyException($"The sandbox path \"{path}\" is relative; give a full path.");

        var full = Trimmed(Path.GetFullPath(candidate));
        ThrowIfRoot(full, path);
        var resolved = Trimmed(links.Resolve(full));
        ThrowIfRoot(resolved, path);
        return OperatingSystem.IsWindows() ? WithUpperDriveLetter(resolved) : resolved;
    }

    private static string WithoutExtendedPrefix(string path)
    {
        if (path.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase))
            return @"\\" + path[ExtendedUncPrefix.Length..];
        return path.StartsWith(ExtendedPrefix, StringComparison.Ordinal) ? path[ExtendedPrefix.Length..] : path;
    }

    private static string Trimmed(string path) => Path.TrimEndingDirectorySeparator(path);

    private void ThrowIfRoot(string full, string original)
    {
        if (PathComparer.Equals(Trimmed(Path.GetPathRoot(full) ?? ""), full))
            throw new SandboxPolicyException(
                $"The sandbox path \"{original}\" is the root of a drive or of the file system; give a folder under it.");
    }

    private static string WithUpperDriveLetter(string path) =>
        path.Length >= 2 && path[1] == ':' && char.IsAsciiLetterLower(path[0])
            ? char.ToUpperInvariant(path[0]) + path[1..]
            : path;
}
