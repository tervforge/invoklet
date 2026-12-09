namespace Invoklet.Services.Recovery;

/// <summary>
/// What to open for the unsaved drafts of Invoklet windows that closed while this one was not running. A draft of a file
/// already open here (or in an earlier imported draft) becomes an untitled copy that names the file, so neither version is
/// overwritten; the others reopen their file, keeping the baseline they were edited against, so a later save still asks
/// about changes on disk. An untitled draft stays unsaved.
/// </summary>
internal sealed record RecoveryImportPlan(IReadOnlyList<RecoveryTab> Tabs, string? Notice)
{
    /// <param name="isOpen">Whether a tab of this window already has the file.</param>
    public static RecoveryImportPlan For(IReadOnlyList<RecoveryImport> imports, Func<string, bool> isOpen)
    {
        var drafts = imports.SelectMany(i => i.Tabs).ToList();
        if (drafts.Count == 0) return new([], null);

        var claimed = new HashSet<string>(FilePaths.Comparer);
        var tabs = new List<RecoveryTab>(drafts.Count);
        var copies = 0;
        foreach (var draft in drafts)
        {
            var frame = draft;
            if (draft.FilePath is { } path && (isOpen(path) || claimed.Contains(path)))
            {
                copies++;
                frame = draft with
                {
                    FilePath = null,
                    OriginalPath = path,
                    Title = $"{Path.GetFileNameWithoutExtension(path)} (from another window)",
                    BaselineKnown = false,
                    DiskHash = null,
                    IsDirty = true,
                };
            }
            else if (draft.FilePath is null) frame = draft with { IsDirty = true };
            if (frame.FilePath is { } kept) claimed.Add(kept);
            tabs.Add(frame);
        }

        var notice = drafts.Count == 1
            ? "Restored 1 unsaved draft from another Invoklet window."
            : $"Restored {drafts.Count} unsaved drafts from other Invoklet windows.";
        if (copies > 0)
            notice += copies == 1
                ? " Its file was already open here, so it is an untitled copy that names the file."
                : $" {copies} of them are untitled copies because their files were already open here.";
        return new(tabs, notice);
    }
}
