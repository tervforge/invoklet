using System.Runtime.ExceptionServices;
using Invoklet.Contracts;
using Invoklet.Contracts.Connections;
using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;

namespace Invoklet.Services;

/// <summary>What a tab hands over to run its script, read on the UI thread when the run starts.</summary>
/// <param name="Language">The language whose host runs the script.</param>
/// <param name="Script">The code to run: the whole script, or the selection.</param>
/// <param name="IsSelection">Only the selection runs; it runs as Statements whatever the script's own kind.</param>
/// <param name="Debug">Run under the debugger.</param>
/// <param name="FrontMatter">A snapshot of the script's header; null for an untitled tab never saved.</param>
/// <param name="FilePath">The script's file; null when untitled.</param>
/// <param name="ScriptDirectory">Where relative paths in the script's connections are read from.</param>
/// <param name="SecretFingerprint">The saved file's hash a secret approval is tied to; see <see cref="FingerprintOf"/>.</param>
internal sealed record ScriptRunInput(
    string Language,
    string Script,
    bool IsSelection,
    bool Debug,
    MdRunFrontMatter? FrontMatter,
    string? FilePath,
    string? ScriptDirectory,
    string? SecretFingerprint)
{
    /// <summary>
    /// A secret approval belongs to the file as saved: only a whole, saved script whose disk state is known carries its hash.
    /// A selection skips the save, so its approval applies only to this execution.
    /// </summary>
    public static string? FingerprintOf(bool isSelection, bool isDirty, bool requiresBaselineConfirmation, byte[]? diskHash) =>
        !isSelection && !isDirty && !requiresBaselineConfirmation && diskHash is { } hash ? Convert.ToHexString(hash) : null;
}

/// <summary>How a run that reached its host ended; a failure is thrown instead.</summary>
internal sealed record ScriptRunOutcome(bool Cancelled, RunResult? Result);

/// <summary>
/// The part of a run between its checks and its clean-up: the request, the connection schemas a build needs, the generated
/// connection code and the host. It is called on the UI thread and comes back to it; the slow parts run off it.
/// </summary>
/// <param name="buildRequest">The tab's request for a header snapshot (its build folder, SDK and debugger choices); on the UI thread.</param>
/// <param name="generatedConnections">The client code of the script's connections; off the UI thread.</param>
internal sealed class ScriptRunExecution(
    ScriptHostRunner hostRunner,
    ConnectionSchemas? schemas,
    Func<MdRunFrontMatter?, ExecutionRequest> buildRequest,
    Func<MdRunFrontMatter?, string?, GeneratedConnections?> generatedConnections)
{
    /// <param name="readingSchemas">The schemas of these connections are about to be read; on the UI thread.</param>
    /// <param name="breakpoints">The enabled breakpoints, read on the UI thread just before the host starts.</param>
    /// <exception cref="OperationCanceledException">The run was stopped before its host ended.</exception>
    public async Task<ScriptRunOutcome> ExecuteAsync(ScriptRunInput input, Action<IReadOnlyList<MdRunConnection>> readingSchemas,
        Func<IReadOnlyList<(int Line, string? Condition, string? HitCondition)>> breakpoints, ScriptHostCallbacks callbacks,
        CancellationToken ct)
    {
        var secrets = new ScriptSecretContext(input.FilePath, input.SecretFingerprint);
        var request = buildRequest(input.FrontMatter) with { SecretContext = secrets };
        // A gRPC server's classes are part of the build: read the ones not read yet, and try again those that failed
        // (the server may be up now).
        if (schemas is { } known && input.FrontMatter?.Connections is { Count: > 0 } connections)
        {
            readingSchemas(connections);
            await Task.Run(() => known.EnsureForScriptAsync(connections, input.ScriptDirectory, ConnectionSchemaRefresh.Failed, secrets, ct), ct);
        }
        ct.ThrowIfCancellationRequested();
        if (input.IsSelection) request = request with { Kind = MdRunKind.Statements };
        // They name the host's source file once it exists.
        var enabledBreakpoints = breakpoints();

        return await Task.Run(async () =>
        {
            var generated = generatedConnections(input.FrontMatter, input.ScriptDirectory);
            ct.ThrowIfCancellationRequested();
            var result = await hostRunner.ExecuteAsync(
                new ScriptHostRun(input.Language, request with { Connections = generated }, input.Script, input.Debug, enabledBreakpoints),
                callbacks, ct);
            if (result.Error is not null) ExceptionDispatchInfo.Capture(result.Error).Throw();
            return new ScriptRunOutcome(result.Cancelled, result.RunResult);
        }, ct);
    }
}
