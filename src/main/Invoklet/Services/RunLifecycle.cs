using Invoklet.Contracts.Models;

namespace Invoklet.Services;

/// <summary>
/// The state of one tab's runs: at most one run at a time, the protocol of a restart, and the generations that
/// let the work of an earlier run (a callback posted to the UI, a prompt) tell it is no longer the current one.
/// It owns nothing that runs: the host, its cancellation and the clean-up stay with the tab, which asks this
/// class whether it may start, whether it was stopped meanwhile and whether a late callback still counts.
/// The state changes on the UI thread. The generations are also read from any thread, as the host reports
/// its events on its own: they are read and written with the memory ordering that makes a stop visible to
/// such a reader at once. The rest is for the UI thread alone.
/// </summary>
internal sealed class RunLifecycle
{
    private Task? _active;
    private int _runGeneration;
    private int _stopGeneration;

    /// <summary>
    /// Counts the runs that started, and every stop: a callback of an earlier run compares its own. May be read
    /// from any thread.
    /// </summary>
    internal int RunGeneration => Volatile.Read(ref _runGeneration);

    /// <summary>Counts the stops: whoever began before one sees it has been stopped.</summary>
    internal int StopGeneration => Volatile.Read(ref _stopGeneration);

    /// <summary>A run is executing (from its host being created to its clean-up).</summary>
    internal bool InProgress { get; private set; }

    /// <summary>A run waits for its save, possibly for the user's answer: another one does not start.</summary>
    internal bool SavingBeforeRun { get; private set; }

    internal bool Restarting { get; private set; }

    /// <summary>A restart has stopped the run and waits for it to end; a stop meanwhile cancels the restart.</summary>
    internal bool RestartRequested { get; private set; }

    /// <summary>A run was started and has not finished.</summary>
    internal bool IsBusy => _active is { IsCompleted: false };

    /// <summary>A selection runs only when nothing else does and no restart is under way.</summary>
    internal bool CanStartSelection => !Restarting && !IsBusy;

    /// <summary>The core of a run may begin: none is executing and none waits for its save.</summary>
    internal bool CanBegin => !InProgress && !SavingBeforeRun;

    /// <summary>Starts a run unless one is busy; the body is the run, whose end ends it.</summary>
    internal Task Start(Func<Task> run) => IsBusy ? Task.CompletedTask : _active = run();

    internal void BeginSaving() => SavingBeforeRun = true;

    internal void EndSaving() => SavingBeforeRun = false;

    /// <summary>The run is executing now. Returns its generation.</summary>
    internal int Begin()
    {
        InProgress = true;
        return Interlocked.Increment(ref _runGeneration);
    }

    internal void End() => InProgress = false;

    /// <summary>The user stopped the run: what began before this is stale, and a restart waiting for it is off.</summary>
    internal void Stop()
    {
        RestartRequested = false;
        Interlocked.Increment(ref _stopGeneration);
        Interlocked.Increment(ref _runGeneration);
    }

    /// <summary>Whether the run of <paramref name="generation"/> is still the current one; callable from any thread.</summary>
    internal bool IsCurrent(int generation) => generation == RunGeneration;

    // The stage the current run reached, which names the stage that failed: written as the host reports it, on whichever thread
    // that is, so it is already current when the run ends even if the status update posted for it has not been processed yet.
    // The stage goes with the generation of the run that reported it, in one value written at once, and counts only while that
    // run is the current one: a late report of a stopped run (between a check of its generation and a separate write, the user
    // could stop it and start the next) can't name its stage for the next run. -1 before any.
    private long _stage = -1;

    /// <summary>The stage the current run reached, or null when it reported none. May be read from any thread.</summary>
    internal RunStage? StageReached =>
        Volatile.Read(ref _stage) is var value && value >= 0 && (int)(value >> 32) == RunGeneration ? (RunStage)(int)value : null;

    /// <summary>Records the stage the run of <paramref name="generation"/> reached. May be called from any thread.</summary>
    internal void ReachStage(int generation, RunStage stage)
    {
        var value = ((long)generation << 32) | (uint)stage;
        // A run's report never replaces a later run's: compared and swapped in one step, as the next run may report meanwhile.
        for (var seen = Volatile.Read(ref _stage); seen < 0 || (int)(seen >> 32) <= generation;)
        {
            var was = Interlocked.CompareExchange(ref _stage, value, seen);
            if (was == seen) return;
            seen = was;
        }
    }

    internal bool IsStoppedSince(int stopGeneration) => stopGeneration != StopGeneration;

    /// <summary>
    /// Stops the run that is busy, waits for it to end and starts the next one. Another restart meanwhile is
    /// ignored, and so is the start when the run was stopped by the user while the restart waited.
    /// </summary>
    /// <param name="stop">Stops the run (the tab's Stop, which also calls <see cref="Stop"/>).</param>
    /// <param name="waiting">Shows that the restart waits.</param>
    /// <param name="start">Starts the next run.</param>
    internal async Task RestartAsync(Action stop, Action waiting, Func<Task> start)
    {
        if (Restarting) return;
        Restarting = true;
        try
        {
            var previous = _active;
            if (previous is { IsCompleted: false })
            {
                stop();
                RestartRequested = true;
                waiting();
                await previous;
                if (!RestartRequested) return;
            }

            RestartRequested = false;
            await start();
        }
        finally
        {
            Restarting = false;
            RestartRequested = false;
        }
    }
}
