using Avalonia.Threading;
using Invoklet.Contracts;
using Invoklet.Contracts.Models;

namespace Invoklet.Services;

/// <summary>What a tab shows of the events a script host reports while it runs.</summary>
internal interface IRunEventView
{
    /// <summary>The tab was closed: nothing more is shown.</summary>
    bool IsClosed { get; }

    void ShowStage(RunStage stage, string? detail);

    /// <summary>Called on the host's thread, as soon as the build is there.</summary>
    void ShowIl(string binaryPath, int generation);

    void RefreshPackages();

    void AppendOutput(string data, OutputKind kind);

    void ShowInputPrompt(string? prompt, bool isPassword);
}

/// <summary>
/// Brings the events of one run's host to its tab. A host reports on its own thread: the stage is recorded at once with
/// the run's generation (a late report must not name its stage for the next run), the IL is taken as soon as the build is
/// there, and everything else is posted to the UI. A posted action only runs while its run is still the current one and,
/// when it came from a host, while that host is still the running one.
/// </summary>
internal sealed class RunEventRouter(
    RunLifecycle run, int generation, IDispatcher ui, Func<ILanguageHost?> runningHost, IRunEventView view)
{
    public void Post(Action action, ILanguageHost? expectedHost = null)
    {
        // Captured while the host is still the active one: the dispatcher callback may run after normal completion has
        // cleared the running host; the generation still protects the queued action from Stop/Restart and a replacement host.
        if (expectedHost is not null && !ReferenceEquals(expectedHost, runningHost())) return;
        ui.Post(() =>
        {
            if (!view.IsClosed && run.IsCurrent(generation)) action();
        });
    }

    public void Handle(ILanguageHost host, HostExecutionEvent @event)
    {
        switch (@event)
        {
            case HostExecutionEvent.Stage stage:
                run.ReachStage(generation, stage.Value);
                Post(() => view.ShowStage(stage.Value, stage.Detail), host);
                break;
            case HostExecutionEvent.Compiled compiled:
                if (!ReferenceEquals(host, runningHost()) || !run.IsCurrent(generation)) return;
                view.ShowIl(compiled.BinaryPath, generation);
                Post(view.RefreshPackages, host);
                break;
            case HostExecutionEvent.Output output:
                Post(() => view.AppendOutput(output.Data, output.Kind), host);
                break;
            case HostExecutionEvent.InputRequested input:
                Post(() => view.ShowInputPrompt(input.Prompt, input.IsPassword), host);
                break;
        }
    }
}
