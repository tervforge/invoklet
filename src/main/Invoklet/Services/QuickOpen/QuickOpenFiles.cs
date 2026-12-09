namespace Invoklet.Services.QuickOpen;

/// <summary>What Quick Open reads from disk: modification times, the other files of the scripts folder and file text.</summary>
internal static class QuickOpenFiles
{
    /// <summary>Text is not read past this size, for the box's content search.</summary>
    public const long MaxTextLength = 1_048_576;

    public static DateTime? LastWrite(string path)
    {
        try
        {
            return File.Exists(path) ? File.GetLastWriteTime(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Files of the scripts folder, without the folders that build and source control keep.</summary>
    public static IEnumerable<string> EnumerateFolder(string root, CancellationToken ct)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        foreach (var path in Directory.EnumerateFiles(root, "*", options))
        {
            ct.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);
            if (relative.Any(part => part is "bin" or "obj" or ".git" or "node_modules")) continue;
            yield return path;
        }
    }

    /// <summary>The file's text, or null when it is too large or can't be read.</summary>
    public static async Task<string?> ReadTextAsync(string path, CancellationToken ct)
    {
        try
        {
            if (new FileInfo(path).Length > MaxTextLength) return null;
            return await File.ReadAllTextAsync(path, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
