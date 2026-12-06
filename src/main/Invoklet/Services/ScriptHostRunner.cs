using Invoklet.Contracts;
using Invoklet.Contracts.Debugging;
using Invoklet.Contracts.Models;
using Invoklet.UserControls.Models;

namespace Invoklet.Services;

/// <summary>One run of a script in a language host.</summary>
/// <param name="Language">The language whose host runs the script.</param>
/// <param name="Request">What the host is created with.</param>
/// <param name="Script">The code to run.</param>
/// <param name="Debug">Run under the debugger when the host supports it; otherwise the script runs normally.</param>
/// <param name="Breakpoints">The enabled breakpoints, set in the host's source file before a debug run starts.</param>
internal sealed record ScriptHostRun(
    string Language,
    ExecutionRequest Request,
    string Script,
    bool Debug,
    IReadOnlyList<(int Line, string? Condition, string? HitCondition)> Breakpoints);

/// <summary>What a host reports during a run, on the host's own thread, each with the host that reports it.</summary>
/// <param name="Started">The host is created; called before the script starts.</param>
/// <param name="Event">Output, stages, builds and input requests.</param>
/// <param name="BreakpointHit">The debugger stopped; debug runs only.</param>
/// <param name="BreakpointVerified">The debugger accepted or rejected a breakpoint; debug runs only.</param>
internal sealed record ScriptHostCallbacks(
    Action<ILanguageHost> Started,
    Action<ILanguageHost, HostExecutionEvent> Event,
    Action<ILanguageHost, IBreakpointHitContext> BreakpointHit,
    Action<ILanguageHost, IBreakpoint, bool, string?> BreakpointVerified);

/// <summary>Creates the host for a script, runs or debugs the script in it and disposes it.</summary>
internal sealed class ScriptHostRunner(ILanguageHostRegistry registry)
{
    public async Task<HostExecutionResult> ExecuteAsync(ScriptHostRun run, ScriptHostCallbacks callbacks, CancellationToken cancellationToken)
    {
        await using var host = registry.Create(run.Language, run.Request);
        callbacks.Started(host);
        if (!run.Debug || !host.Supports(LanguageHostCapabilities.Debug))
            return await HostExecutionAdapter.RunAsync(host, run.Script, @event => callbacks.Event(host, @event), cancellationToken);

        // The file the host compiles and its debugger reports breakpoints in.
        var sourceFilePath = host.SourceFilePath ?? "";
        foreach (var (line, condition, hitCondition) in run.Breakpoints)
            BreakpointHostBridge.Add(host, sourceFilePath, line, condition, hitCondition);
        host.BreakpointHit += context => callbacks.BreakpointHit(host, context);
        host.BreakpointVerified += (breakpoint, verified, message) => callbacks.BreakpointVerified(host, breakpoint, verified, message);
        return await HostExecutionAdapter.DebugAsync(host, run.Script, @event => callbacks.Event(host, @event), cancellationToken);
    }
}
