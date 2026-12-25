namespace Invoklet.Sandbox.Windows;

/// <summary>What the job object around a sandboxed process enforces for a policy.</summary>
/// <param name="ActiveProcessLimit">The most processes that may run in the job at once, or null for no limit.</param>
/// <param name="JobMemoryLimitBytes">The most memory all processes of the job may commit, or null for no limit.</param>
/// <param name="ChildProcessesBlocked">Whether the process is created with the policy that stops it creating any
/// child process at all.</param>
internal sealed record WindowsJobLimits(int? ActiveProcessLimit, long? JobMemoryLimitBytes, bool ChildProcessesBlocked)
{
    /// <summary>The native memory the runtime itself needs above the managed heap: code, stacks, native libraries. The
    /// job's memory limit is the policy's limit plus this, while the managed heap gets the policy's limit exactly.</summary>
    public const long RuntimeHeadroomBytes = 256L * 1024 * 1024;

    public static WindowsJobLimits For(SandboxPolicy policy)
    {
        var blocked = policy.ProcessAccess == ProcessAccess.None;
        return new WindowsJobLimits(
            blocked ? 1 : policy.ProcessLimit,
            policy.MemoryLimitBytes + RuntimeHeadroomBytes,
            blocked);
    }
}
