using Microsoft.Extensions.Logging;

namespace Invoklet.Services.Recovery;

/// <summary>An open tab as draft recovery sees it.</summary>
internal sealed record DraftTab(object Handle, string Name, bool IsDirty);

/// <summary>The window's tabs and session, as draft recovery restores and checkpoints them.</summary>
internal interface IDraftWorkspace
{
    /// <summary>The window was closed: nothing more is opened.</summary>
    bool IsClosed { get; }

    bool HasTabs { get; }

    Guid? ActiveTabId { get; }

    bool IsOpen(string path);

    /// <summary>The file-backed session: the files that were open, without their drafts.</summary>
    void RestoreSession();

    void PersistSession();

    /// <summary>Opens the drafts of the last checkpoint and activates <paramref name="activeId"/>'s tab, or the first.</summary>
    void RestoreDrafts(IReadOnlyList<RecoveryTab> drafts, Guid? activeId);

    /// <summary>Opens drafts of other windows beside the open tabs; the active tab stays.</summary>
    void ImportDrafts(IReadOnlyList<RecoveryTab> drafts);

    /// <summary>The tabs once every editor exists and no save or workspace operation runs, without <paramref name="exclude"/>.</summary>
    Task<IReadOnlyList<DraftTab>> WaitForPendingWorkAsync(object? exclude);

    /// <summary>The tab's draft as it is now; throws when its editor cannot give one.</summary>
    RecoveryTab Capture(DraftTab tab);

    /// <summary>Save All of <paramref name="tabs"/>, with the usual questions; false when any is cancelled or fails.</summary>
    Task<bool> SaveAllAsync(IReadOnlyList<DraftTab> tabs);

    void ShowNotice(string? notice);

    void ShowRestoring(bool restoring);
}

/// <summary>
/// Draft recovery of a window: restoring the drafts of the last checkpoint and those of other windows at startup, and
/// checkpointing them when a tab or the app closes. A failed restore turns it off for the rest of the session, so the
/// normal save confirmations apply. Checkpoints, exit and tab closing take turns.
/// </summary>
internal sealed class DraftRecovery(IDraftWorkspace workspace, IRecoveryStore? store, ISessionRecoveryCoordinator? coordinator,
    bool enabled, IWindowService windows, ILogger logger)
{
    private readonly SemaphoreSlim _gate = new(1);
    private Task? _restore;
    private long _revision;
    private bool _failed;
    private string? _importNotice;

    public bool IsOn => enabled && store is not null && coordinator is not null && !_failed;

    public Task RestoreAsync() => _restore ??= RestoreShowingProgressAsync();

    /// <summary>Done when the restore has finished, or at once when it has not started.</summary>
    public Task Restored => _restore ?? Task.CompletedTask;

    private async Task RestoreShowingProgressAsync()
    {
        workspace.ShowRestoring(true);
        try { await RestoreCoreAsync(); }
        finally { workspace.ShowRestoring(false); }
    }

    private async Task RestoreCoreAsync()
    {
        if (!IsOn) { workspace.RestoreSession(); return; }
        try
        {
            var loaded = await coordinator!.LoadAsync();
            if (workspace.IsClosed) return;
            if (loaded.Snapshot is not { } snapshot)
            {
                workspace.RestoreSession();
                Import(loaded.Imports);
                workspace.ShowNotice(JoinNotice(_importNotice, loaded.Warning));
                return;
            }

            _revision = snapshot.Revision;
            if (snapshot.HasDuplicatePaths(FilePaths.Comparer)) throw new InvalidDataException("Duplicate recovery paths.");
            // An empty checkpoint means the user closed all tabs: no blank tab is created for it; only a missing
            // snapshot falls back to the file-backed session above.
            workspace.RestoreDrafts(snapshot.Tabs, snapshot.ActiveTab);
            Import(loaded.Imports);
            workspace.PersistSession();
            workspace.ShowNotice(JoinNotice(_importNotice, loaded.Warning));
        }
        catch (Exception ex)
        {
            _failed = true;
            logger.LogWarning("Could not restore drafts ({ErrorType})", ex.GetType().Name);
            workspace.ShowNotice("Saved drafts could not be read and have been kept unchanged. File-backed session restoration and normal save confirmations will be used."
                + (store?.Warning is { } details ? "\n" + details : ""));
            if (!workspace.IsClosed && !workspace.HasTabs) workspace.RestoreSession();
        }
    }

    // Opens the drafts of other Invoklet windows (RecoveryImportPlan). Nothing is checkpointed here: the next checkpoint
    // (closing a tab or the app) records the imports, and until then their sessions stay locked and unchanged, so a crash
    // only offers the same drafts again.
    private void Import(IReadOnlyList<RecoveryImport> imports)
    {
        var plan = RecoveryImportPlan.For(imports, workspace.IsOpen);
        if (plan.Tabs.Count == 0) return;
        workspace.ImportDrafts(plan.Tabs);
        _importNotice = plan.Notice;
    }

    private static string? JoinNotice(string? first, string? second) =>
        first is null ? second : second is null ? first : first + "\n" + second;

    /// <summary>
    /// Closing the app. Once the restore, the editors and any pending save or file operation have finished: without
    /// unsaved tabs the workspace is checkpointed; otherwise the user chooses Save All (any cancel or failure keeps the
    /// app open, without undoing saves already made), Keep in Stash (closes only once the drafts are durably
    /// checkpointed) or Cancel. True means the app may close; null that draft recovery is off, so the normal
    /// confirmations apply.
    /// </summary>
    public async Task<bool?> ConfirmExitAsync()
    {
        if (_restore is { } restoring) await restoring;
        if (!IsOn) return null;
        await _gate.WaitAsync();
        try
        {
            IReadOnlyList<DraftTab> tabs;
            try { tabs = await workspace.WaitForPendingWorkAsync(null); }
            catch (Exception ex)
            {
                // Not knowing which tabs are unsaved must not close anything.
                logger.LogWarning("Could not finish pending work before closing ({ErrorType})", ex.GetType().Name);
                await windows.ShowErrorAsync("Not Closed",
                    "A save or file operation did not finish. Nothing has been closed; try closing again.");
                return false;
            }

            var unsaved = tabs.Where(tab => tab.IsDirty).ToList();
            if (unsaved.Count == 0) return await CheckpointCoreAsync(null);
            switch (await windows.ShowExitUnsavedDialogAsync(unsaved.Select(tab => tab.Name).ToList()))
            {
                case ExitUnsavedChoice.KeepInStash:
                    return await CheckpointCoreAsync(null);
                case ExitUnsavedChoice.SaveAll:
                    if (!await workspace.SaveAllAsync(unsaved)) return false;
                    // The session (which files are open, the active tab) is still kept for the next start.
                    return await CheckpointCoreAsync(null);
                default:
                    return false;
            }
        }
        finally { _gate.Release(); }
    }

    public async Task<bool> CheckpointAsync()
    {
        if (_restore is { } restoring) await restoring;
        if (!IsOn) return false;
        await _gate.WaitAsync();
        try { return await CheckpointCoreAsync(null); }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// Closes a tab once <paramref name="resolveUnsaved"/> allows it and, with recovery on, the drafts without it are
    /// checkpointed; otherwise it stays open.
    /// </summary>
    public async Task CloseTabAsync(object tab, Func<Task<bool>> resolveUnsaved, Action close)
    {
        await _gate.WaitAsync();
        try
        {
            if (!await resolveUnsaved()) return;
            if (IsOn && !await CheckpointCoreAsync(tab)) return;
            close();
        }
        finally { _gate.Release(); }
    }

    private async Task<bool> CheckpointCoreAsync(object? exclude)
    {
        try
        {
            var tabs = await workspace.WaitForPendingWorkAsync(exclude);
            var drafts = tabs.Select(workspace.Capture).ToList();
            await coordinator!.CommitAsync(RecoverySnapshot.Checkpoint(++_revision, drafts, workspace.ActiveTabId));
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Could not checkpoint drafts ({ErrorType})", ex.GetType().Name);
            await windows.ShowErrorAsync("Drafts Not Saved",
                "Draft recovery could not be saved. Nothing has been closed. Check free space and permissions, then close again to retry, or save your files manually.");
            return false;
        }
    }
}
