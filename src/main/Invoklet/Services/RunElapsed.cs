namespace Invoklet.Services;

/// <summary>How long a run took, as the status bar shows it: whole seconds while it goes, more exactly once it ended.</summary>
internal static class RunElapsed
{
    /// <summary>The time so far of a run still going.</summary>
    public static string Running(TimeSpan elapsed) => $"{(int)elapsed.TotalSeconds} s";

    /// <summary>The time a finished run took.</summary>
    public static string Finished(TimeSpan elapsed) => elapsed switch
    {
        { TotalSeconds: < 1 } => $"{elapsed.TotalMilliseconds:F0} ms",
        { TotalMinutes: < 1 } => $"{elapsed.TotalSeconds:F2} s",
        _ => $"{(int)elapsed.TotalMinutes}m {elapsed.Seconds}s",
    };
}
