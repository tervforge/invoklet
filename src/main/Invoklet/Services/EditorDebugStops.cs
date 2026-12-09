using Invoklet.Contracts;
using Invoklet.Contracts.Debugging;
using Invoklet.Contracts.Models;
using Invoklet.UserControls.Models;

namespace Invoklet.Services;

/// <summary>What a tab shows of a debugger stop.</summary>
internal interface IEditorDebugStopView
{
    /// <summary>The stop the debuggee waits in, null while it runs.</summary>
    IBreakpointHitContext? CurrentStop { get; set; }

    RunState RunState { get; set; }

    int CaretLine { get; }

    ILanguageHost? RunningHost { get; }

    /// <summary>The cancellation of the current run; read only while <see cref="RunningHost"/> is set.</summary>
    CancellationToken RunToken { get; }

    /// <summary>Marks <paramref name="line"/> in the editor and shows the stop in the debugger panel.</summary>
    void ShowStop(IBreakpointHitContext stop, int line);

    void ClearStop();

    /// <summary>Kept for the end of the run, which then reports the exception instead of success.</summary>
    void KeepUnhandled(DebugExceptionInfo exception);

    void ShowStatus(string text, string colorKey);

    void InvalidateHoverTooltip();

    void CancelWatchEvaluations();

    /// <summary>Evaluates every watch expression again, against the current stop.</summary>
    void EvaluateWatches();

    void ShowError(Exception error);
}

/// <summary>
/// The stops of a tab's debug run: entering one, resuming from it by a step, Continue or Run to Cursor, and pausing the
/// running debuggee. Watch values and hover tips belong to one stop, so both are dropped whenever the stop changes.
/// </summary>
internal sealed class EditorDebugStops(IEditorDebugStopView view)
{
    public void Enter(IBreakpointHitContext stop)
    {
        view.CancelWatchEvaluations();
        view.InvalidateHoverTooltip();
        view.CurrentStop = stop;
        view.RunState = RunState.Paused;
        view.ShowStop(stop, stop.CallStack.Count > 0 ? stop.CallStack[0].Line : stop.Breakpoint.Line);
        view.EvaluateWatches();

        if (stop.StopReason == DebugStopReason.Exception)
        {
            if (stop.Exception is { IsUnhandled: true } unhandled) view.KeepUnhandled(unhandled);
            view.ShowStatus($"Paused on {DebugPanelViewModel.ShortTypeName(stop.Exception)}", "Invoklet.Status.ErrorBrush");
        }
        else
        {
            view.ShowStatus("Paused", "Invoklet.Status.PausedBrush");
        }
    }

    public void Resume(DebugAction action)
    {
        view.CancelWatchEvaluations();
        Leave()?.Resume(action);
    }

    // The failures of these two are shown, not thrown: they are started from UI events with nobody to await them.
    public async Task RunToCursorAsync()
    {
        if (view.CurrentStop is null) return;
        try
        {
            var line = view.CaretLine;
            await Leave()!.RunToCursorAsync(line);
        }
        catch (OperationCanceledException)
        {
            // The run stopped on its own while Run to Cursor was in flight.
        }
        catch (Exception ex)
        {
            view.ShowError(ex);
        }
    }

    public async Task PauseAsync()
    {
        if (view.RunState != RunState.RunDebug || view.RunningHost is not { } host) return;
        try
        {
            await host.PauseAsync(view.RunToken);
        }
        catch (OperationCanceledException)
        {
            // The run stopped on its own (the debuggee exited) while Pause was in flight.
        }
        catch (Exception ex)
        {
            view.ShowError(ex);
        }
    }

    // The tab stops showing the stop; returns the stop that was left.
    private IBreakpointHitContext? Leave()
    {
        var stop = view.CurrentStop;
        view.InvalidateHoverTooltip();
        view.CurrentStop = null;
        view.RunState = RunState.RunDebug;
        view.ClearStop();
        view.ShowStatus("Process", "Invoklet.Status.RunningBrush");
        return stop;
    }
}
