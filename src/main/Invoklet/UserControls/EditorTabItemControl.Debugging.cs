using Avalonia.Controls;
using Avalonia.Interactivity;
using Invoklet.Contracts.Debugging;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Contracts.Models;
using Invoklet.UserControls.Models;

namespace Invoklet.UserControls;

// The debugger side of the tab: stepping, pausing, breakpoint options, stops and watch expressions.
public partial class EditorsTabItemControl
{
    private void DbgStepOver_Click(object? sender, RoutedEventArgs e) => ResumeDebug(DebugAction.StepOver);
    private void DbgStepIn_Click(object? sender, RoutedEventArgs e) => ResumeDebug(DebugAction.StepIn);
    private void DbgStepOut_Click(object? sender, RoutedEventArgs e) => ResumeDebug(DebugAction.StepOut);

    private void DbgPause_Click(object? sender, RoutedEventArgs e) => Pause();

    private void DbgRunToCursor_Click(object? sender, RoutedEventArgs e) => RunToCursor();

    // Also reached from Run → Pause in the main menu, which is enabled whatever the run state.
    public async void Pause()
    {
        if (_vm.RunState != RunState.RunDebug) return;
        try
        {
            if (State.RunningHost is not null)
                await State.RunningHost.PauseAsync(State.RunCts!.Token);
        }
        catch (OperationCanceledException)
        {
            // The run stopped on its own (e.g. debuggee exited) while Pause was in flight — not a
            // real failure, nothing to report.
        }
        catch (Exception ex)
        {
            // async void — an uncaught exception here would crash the whole process.
            // Surface it the same way a failed Run does, instead of losing it entirely.
            AppendError(ex);
        }
    }

    public async void RunToCursor()
    {
        try
        {
            if (State.CurrentDebugCtx is null) return;
            var line = State.Editor.TextArea.Caret.Line;
            var ctx = LeaveDebugStop()!;
            UpdateOutputUi();
            await ctx.RunToCursorAsync(line);
        }
        catch (OperationCanceledException)
        {
            // The run stopped on its own while Run to Cursor was in flight — not a real failure.
        }
        catch (Exception ex)
        {
            // async void — an uncaught exception here would crash the whole process.
            // Surface it the same way a failed Run does, instead of losing it entirely.
            AppendError(ex);
        }
    }

    private Windows.BreakpointConditionDialog? _breakpointDialog;
    internal Windows.BreakpointConditionDialog? BreakpointDialog => _breakpointDialog;

    private async void OnBreakpointRightClicked(int line, Avalonia.CodeTextEditor.Breakpoints.IBreakpoint? bp)
    {
        await RunUiActionAsync(() => EditBreakpointOptionsAsync(line, bp), "Editing breakpoint options");
    }

    private async Task EditBreakpointOptionsAsync(int line, Avalonia.CodeTextEditor.Breakpoints.IBreakpoint? bp)
    {
        if (_disposed) return;
        _breakpointDialog?.Close();
        var editor = State.Editor;
        var offset = editor.Document.GetLineByNumber(line).Offset;
        using var panel = new BreakpointConditionEditor(bp?.Condition, bp?.HitCondition, bp?.IsEnabled ?? true,
            (expression, ct) =>
            {
                var code = editor.Text;
                return Task.Run(() => _intelliSense?.AnalyzeBreakpointConditionAsync(code, offset, expression, ct)
                    ?? Task.FromResult<BreakpointConditionAnalysis?>(null), ct);
            });
        if (TopLevel.GetTopLevel(this) is not Window owner) return;

        var dialog = new Windows.BreakpointConditionDialog(panel, owner);
        _breakpointDialog = dialog;
        try
        {
            var result = await dialog.ShowDialog<(string? Condition, string? HitCondition, bool Enabled)?>(owner);
            if (result is { } value && !_disposed)
                ApplyBreakpointOptions(line, value.Condition, value.HitCondition, value.Enabled);
        }
        finally
        {
            if (ReferenceEquals(_breakpointDialog, dialog)) _breakpointDialog = null;
            dialog.Close();
        }
    }

    internal void ApplyBreakpointOptions(int line, string? condition, string? hitCondition, bool enabled)
        => _breakpoints.Apply(line, condition, hitCondition, enabled);

    internal void ResumeDebug(DebugAction action)
    {
        CancelAllWatchEvaluations();
        LeaveDebugStop()?.Resume(action);
        UpdateOutputUi();
    }

    // The editor and the debug panel stop showing the paused state; returns the stop that was left.
    private IBreakpointHitContext? LeaveDebugStop()
    {
        var ctx = State.CurrentDebugCtx;
        InvalidateHoverTooltip();
        State.CurrentDebugCtx = null;
        _vm.RunState = RunState.RunDebug;
        State.Editor.DebugCurrentLine = null;
        _vm.DebugPanel.ClearStop();
        SetStatus("Process", "Invoklet.Status.RunningBrush");
        return ctx;
    }

    internal void OnBreakpointHit(IBreakpointHitContext context)
    {
        var s = State;
        CancelAllWatchEvaluations();
        InvalidateHoverTooltip();
        s.CurrentDebugCtx = context;
        _vm.RunState = RunState.Paused;
        State.Editor.DebugCurrentLine = context.CallStack.Count > 0
            ? context.CallStack[0].Line
            : context.Breakpoint.Line;

        // Switch to Debugger tab so the user sees variables immediately
        if (_outputTabsControl is { } tc) tc.SelectedIndex = 1;
        _vm.DebugPanel.ShowHit(context);

        // Watch expressions are evaluated against whichever frame/scope is current, so refresh them
        // for the new stop — stale values from the previous breakpoint hit would be misleading.
        foreach (var w in _vm.DebugPanel.WatchExpressions) _ = EvaluateWatchAsync(w);

        if (context.StopReason == DebugStopReason.Exception)
        {
            if (context.Exception is { IsUnhandled: true } unhandled)
                s.UnhandledDebugException = unhandled;
            SetStatus($"Paused on {DebugPanelViewModel.ShortTypeName(context.Exception)}", "Invoklet.Status.ErrorBrush");
        }
        else
        {
            SetStatus("Paused", "Invoklet.Status.PausedBrush");
        }

        UpdateOutputUi();
    }

    // Named (not an anonymous lambda) so Dispose can unsubscribe it — this control and
    // its ViewModel are always created/destroyed as a pair today (EditorTabsControl.cs), so it isn't
    // an active leak yet, but leaving it unpaired with the rest of Dispose's own subscriptions
    // (_prefs.Changed/_selectedKindSub) would turn into a real one the moment that assumption changes.
    private void OnWatchExpressionsCollectionChanged(object? sender,
        System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
            foreach (WatchExpression w in e.NewItems)
            {
                w.PropertyChanged += OnWatchExpressionPropertyChanged;
                _ = EvaluateWatchAsync(w);
            }

        if (e.OldItems is not null)
            foreach (WatchExpression w in e.OldItems)
            {
                w.PropertyChanged -= OnWatchExpressionPropertyChanged;
                CancelWatchEvaluation(w);
            }
    }

    private void OnWatchExpressionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WatchExpression.Expression)) return;
        if (sender is WatchExpression w) _ = EvaluateWatchAsync(w);
    }

    private Task EvaluateWatchAsync(WatchExpression w) => _watchEvaluator.EvaluateAsync(w);

    private void CancelWatchEvaluation(WatchExpression w) => _watchEvaluator.Cancel(w);

    private void CancelAllWatchEvaluations() => _watchEvaluator.CancelAll();
}
