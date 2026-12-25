using System.Text;

namespace Invoklet.Sandbox.Windows;

/// <summary>
/// The record of one run's AppContainer and the paths it was granted, kept in a file the run holds open until it has
/// cleaned up. If the host dies first, the file stays and nothing holds it, so the next run of the sandbox finds it,
/// removes the grants, deletes the profile and the run's temporary folder, and then deletes the file.
/// </summary>
internal sealed class GrantJournal : IDisposable
{
    private const string Extension = ".journal";

    private readonly FileStream stream;
    private readonly string path;

    private GrantJournal(FileStream stream, string path)
    {
        this.stream = stream;
        this.path = path;
    }

    /// <summary>Where the journals of this user are kept.</summary>
    public static string DefaultFolder() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Invoklet.Sandbox", "runs");

    /// <summary>Writes the journal of a run before any grant is made, so a crash at any point leaves enough to clean up.</summary>
    public static GrantJournal Open(string folder, JournalEntry entry)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, entry.ProfileName + Extension);
        // Shared for reading only: another process can read it but cannot take it for cleanup while this run lives.
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
        try
        {
            var bytes = Encoding.UTF8.GetBytes(entry.ToText());
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
            return new GrantJournal(stream, path);
        }
        catch
        {
            stream.Dispose();
            TryDelete(path);
            throw;
        }
    }

    /// <summary>Cleans up after every run whose journal no process holds any more. A journal whose cleanup fails stays
    /// for the next try. A journal that is not named for its profile, or that <paramref name="isOwn"/> rejects, is left
    /// alone and nothing it names is touched.</summary>
    public static void Sweep(string folder, Func<JournalEntry, bool> isOwn, Action<JournalEntry> cleanUp)
    {
        if (!Directory.Exists(folder))
            return;
        foreach (var file in Directory.EnumerateFiles(folder, "*" + Extension))
        {
            JournalEntry? entry;
            try
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                entry = JournalEntry.Parse(reader.ReadToEnd());
            }
            catch (IOException)
            {
                continue; // A live run holds it.
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            if (entry is not null)
            {
                if (!string.Equals(Path.GetFileName(file), entry.ProfileName + Extension, StringComparison.OrdinalIgnoreCase)
                    || !isOwn(entry))
                {
                    continue;
                }
                try
                {
                    cleanUp(entry);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                                      or System.Security.AccessControl.PrivilegeNotHeldException)
                {
                    continue;
                }
            }
            TryDelete(file);
        }
    }

    /// <summary>Closes the journal and leaves it, for a later sweep to finish a cleanup that failed now.</summary>
    public void Abandon() => stream.Dispose();

    /// <summary>Closes and deletes the journal once the run has cleaned up after itself.</summary>
    public void Dispose()
    {
        stream.Dispose();
        TryDelete(path);
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>What a journal records about a run: the AppContainer profile, its SID, the run's temporary folder and
/// every path it may have been granted.</summary>
internal sealed record JournalEntry(string ProfileName, string Sid, string TemporaryFolder, IReadOnlyList<string> Paths)
{
    /// <summary>How the name of every run's temporary folder starts.</summary>
    public const string TemporaryFolderPrefix = "invoklet-sandbox-";

    /// <summary>Whether the entry has the shape a run of the sandbox with <paramref name="profilePrefix"/> writes: the
    /// profile name is the prefix, a dot and 32 hexadecimal digits, and the temporary folder is a folder named
    /// <see cref="TemporaryFolderPrefix"/>… directly in <paramref name="temporaryRoot"/>. The SID is checked by the
    /// caller, which can derive it.</summary>
    public bool IsOwnedBy(string profilePrefix, string temporaryRoot)
    {
        var suffix = ProfileName.StartsWith(profilePrefix + ".", StringComparison.Ordinal)
            ? ProfileName[(profilePrefix.Length + 1)..]
            : string.Empty;
        if (suffix.Length != 32 || !suffix.All(char.IsAsciiHexDigitLower))
            return false;
        if (!Path.IsPathFullyQualified(TemporaryFolder))
            return false;
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(TemporaryFolder));
        var parent = Path.GetDirectoryName(folder);
        return parent is not null
               && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(temporaryRoot)), parent,
                   StringComparison.OrdinalIgnoreCase)
               && Path.GetFileName(folder).StartsWith(TemporaryFolderPrefix, StringComparison.OrdinalIgnoreCase)
               && Path.GetFileName(folder).Length > TemporaryFolderPrefix.Length;
    }

    public string ToText() =>
        string.Join('\n', new[] { ProfileName, Sid, TemporaryFolder }.Concat(Paths)) + "\n";

    /// <summary>The entry in <paramref name="text"/>, or null when the file is cut short or empty.</summary>
    public static JournalEntry? Parse(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return lines.Length < 3 ? null : new JournalEntry(lines[0], lines[1], lines[2], lines[3..]);
    }
}
