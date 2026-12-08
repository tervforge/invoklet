using Invoklet.Contracts.Models;

namespace Invoklet.Services;

/// <summary>What the status bar and the results say about a run's progress and how it failed.</summary>
internal static class RunStatusText
{
    /// <summary>The status of a run at <paramref name="stage"/>; only the stage's own progress, never a percentage.</summary>
    public static string Stage(RunStage stage, string? detail)
    {
        var text = stage switch
        {
            RunStage.ReadingConnectionSchemas => "Reading connection schemas…",
            RunStage.RestoringPackages => "Restoring packages…",
            RunStage.GeneratingConnections => "Generating connections…",
            RunStage.Compiling => "Compiling…",
            _ => "Process",
        };
        if (detail is not null && stage != RunStage.Running) text = text[..^1] + $" ({detail})…";
        return text;
    }

    /// <summary>
    /// What a failed run adds to its output (null when the output already says it) and its status: the script's real exit
    /// code, a failed compile or start, and for a failed compile the stage that failed.
    /// </summary>
    public static (string? Message, string Status) Failure(RunResult result, bool selection, RunStage? stageReached) => result.Outcome switch
    {
        // The compiler's own errors are already in the output; for a selection, say why a name
        // declared elsewhere in the script can be missing.
        RunOutcome.CompilationFailed when selection => (
            "Execute Selection compiles only the selected statements: methods, types and variables declared outside the selection are not available.",
            "Compilation failed"),
        RunOutcome.CompilationFailed => (null, stageReached switch
        {
            RunStage.RestoringPackages => "Package restore failed",
            RunStage.GeneratingConnections => "Connection contract failed",
            _ => "Compilation failed",
        }),
        RunOutcome.StartFailed => ("Failed to start the compiled script.", "Error"),
        _ => ($"Process exited with code {result.ExitCode}.", $"Exit code {result.ExitCode}"),
    };
}
