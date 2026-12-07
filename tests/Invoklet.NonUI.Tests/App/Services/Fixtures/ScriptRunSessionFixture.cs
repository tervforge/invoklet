using Invoklet.Contracts;
using Invoklet.Contracts.Models;
using Invoklet.Services;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class ScriptRunSessionFixture
{
    public RunLifecycle Run { get; } = new();
    public FakeView View { get; } = new();
    public static ScriptRunStart Start { get; } = new(Debug: false, new DotnetSdk("net10.0", "net10.0", "10.0.0", ".NET 10"), IsSelection: false);

    public ScriptRunSession CreateSut() => new(Run, View);

    public static Func<ScriptRunAttempt, Task<ScriptRunOutcome>> Exits(int code) =>
        _ => Task.FromResult(new ScriptRunOutcome(false, RunResult.Exited(code)));

    /// <summary>Records what the session asks of the tab, in order.</summary>
    internal sealed class FakeView : IScriptRunSessionView
    {
        public List<string> Calls { get; } = [];
        public RunPreflightOutcome Preflight { get; set; } = new RunMayProceed();
        public Action? DuringCheck { get; set; }
        public Action? DuringStarting { get; set; }
        public (bool Cancelled, RunResult? Result)? Finished { get; private set; }
        public bool IsClosed { get; set; }
        public CancellationTokenSource? RunCts { get; set; }
        public ILanguageHost? RunningHost { get; set; }

        public Task<RunPreflightOutcome> CheckAsync(ScriptRunStart start, Func<bool> stopped)
        {
            Calls.Add("check");
            DuringCheck?.Invoke();
            return Task.FromResult(stopped() ? new RunAborted() : Preflight);
        }

        public void ShowBlocked(RunPreflightOutcome outcome) => Calls.Add("blocked");

        public void ShowStarting(ScriptRunStart start)
        {
            Calls.Add("starting");
            DuringStarting?.Invoke();
        }

        public void ShowCancelledBeforeStart() => Calls.Add("cancelled before start");
        public void ShowFailure(Exception error, RunStage? stage) => Calls.Add($"failure {error.Message} {stage}");

        public Task FlushAsync()
        {
            Calls.Add("flush");
            return Task.CompletedTask;
        }

        public void InvalidateHoverTooltip() => Calls.Add("tooltip");

        public Task ShowFinished(bool cancelled, RunResult? result, bool isSelection, int generation)
        {
            Calls.Add("finished");
            Finished = (cancelled, result);
            return Task.CompletedTask;
        }

        public Task SaveOutputAsync()
        {
            Calls.Add("save");
            return Task.CompletedTask;
        }
    }
}
