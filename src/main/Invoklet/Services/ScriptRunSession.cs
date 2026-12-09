using Invoklet.Contracts;
using Invoklet.Contracts.Models;

namespace Invoklet.Services;

/// <summary>How a run was asked for.</summary>
internal sealed record ScriptRunStart(bool Debug, DotnetSdk Platform, bool IsSelection);

/// <summary>What one run gives its execution: its generation, its cancellation and where to report the host it started.</summary>
internal sealed record ScriptRunAttempt(int Generation, CancellationToken Token, Action<ILanguageHost> Started);

/// <summary>What a tab does around one run of its script.</summary>
internal interface IScriptRunSessionView
{
    /// <summary>The tab was closed: nothing more is shown.</summary>
    bool IsClosed { get; }

    /// <summary>The cancellation of the tab's current run, if any.</summary>
    CancellationTokenSource? RunCts { get; set; }

    ILanguageHost? RunningHost { get; set; }

    /// <summary>The checks before the run (see <see cref="RunPreflight"/>); <paramref name="stopped"/> says whether to give up.</summary>
    Task<RunPreflightOutcome> CheckAsync(ScriptRunStart start, Func<bool> stopped);

    void ShowBlocked(RunPreflightOutcome outcome);

    void ShowStarting(ScriptRunStart start);

    void ShowCancelledBeforeStart();

    /// <summary>Called for every failure, also when the tab was closed (it is still logged).</summary>
    void ShowFailure(Exception error, RunStage? stage);

    /// <summary>Lets what is already queued on the UI thread run first.</summary>
    Task FlushAsync();

    void InvalidateHoverTooltip();

    /// <summary>The end of a run the tab still owns; for a failed run, the task that shows why.</summary>
    Task ShowFinished(bool cancelled, RunResult? result, bool isSelection, int generation);

    Task SaveOutputAsync();
}

/// <summary>
/// One run of a tab's script, from its checks to its clean-up. A stop during the checks, or between them and the run's
/// cancellation, starts nothing. At the end, what the host posted is shown before the end status, the clean-up runs only
/// while this run still owns the tab's cancellation, the run always ends, and its output is saved after a failure is shown.
/// </summary>
internal sealed class ScriptRunSession(RunLifecycle run, IScriptRunSessionView view)
{
    public async Task RunAsync(ScriptRunStart start, Func<ScriptRunAttempt, Task<ScriptRunOutcome>> execute)
    {
        var stopGeneration = run.StopGeneration;
        var preflight = await view.CheckAsync(start,
            () => view.IsClosed || run.RestartRequested || run.IsStoppedSince(stopGeneration));
        if (preflight is not RunMayProceed)
        {
            view.ShowBlocked(preflight);
            return;
        }

        // Stop can be requested while the pre-run checks are completing. Do not create or expose
        // a fresh CTS after that stop generation has already been invalidated.
        if (view.IsClosed || run.IsStoppedSince(stopGeneration)) return;

        view.ShowStarting(start);

        view.RunCts?.Dispose();
        var runCts = new CancellationTokenSource();
        if (view.IsClosed || run.IsStoppedSince(stopGeneration))
        {
            runCts.Dispose();
            if (!view.IsClosed && !run.Restarting) view.ShowCancelledBeforeStart();
            return;
        }
        view.RunCts = runCts;
        var generation = run.Begin();

        var cancelled = false;
        var failureShown = Task.CompletedTask;
        RunResult? runResult = null; // stays null for a debug run — DAP doesn't report an exit code here yet
        ILanguageHost? runHost = null;
        try
        {
            var outcome = await execute(new ScriptRunAttempt(generation, runCts.Token, host =>
            {
                runHost = host;
                view.RunningHost = host;
            }));
            cancelled = outcome.Cancelled;
            runResult = outcome.Result;
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }
        catch (Exception ex)
        {
            view.ShowFailure(ex, run.StageReached);
        }
        finally
        {
            // What the host posted before it returned comes first: its output, its IL, the stage it reached. A host that finishes at once
            // leaves the run's continuation on this thread without a turn of the queue, and its end would be shown before them.
            await view.FlushAsync();

            // A debuggee can terminate without going through ResumeDebug/Stop. Invalidate the
            // snapshot and remove any tooltip before the session is torn down.
            view.InvalidateHoverTooltip();
            try
            {
                if (ReferenceEquals(view.RunningHost, runHost)) view.RunningHost = null;
                try { await runCts.CancelAsync(); }
                finally
                {
                    // Stop invalidates queued callbacks, but this run still owns its final UI cleanup.
                    if (!view.IsClosed && ReferenceEquals(view.RunCts, runCts))
                        failureShown = view.ShowFinished(cancelled, runResult, start.IsSelection, generation);
                }
            }
            finally
            {
                if (ReferenceEquals(view.RunCts, runCts)) view.RunCts = null;
                runCts.Dispose();
                run.End();
            }
            // The run is over when what it says about its end is shown and its output is kept (off the UI thread, in the queue of the writes).
            await failureShown;
            if (!view.IsClosed) await view.SaveOutputAsync();
        }
    }
}
