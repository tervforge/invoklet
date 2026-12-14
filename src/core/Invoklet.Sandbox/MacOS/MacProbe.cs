using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.MacOS;

/// <summary>Whether this macOS and the launcher can enforce a policy, before anything starts.</summary>
internal sealed class MacProbe(IMacSystem system, Func<string, bool> fileExists)
{
    public SandboxSupport Probe(SandboxPolicy policy, string launcherPath)
    {
        var gaps = new List<SandboxGap>();
        if (system.Architecture is not (Architecture.Arm64 or Architecture.X64))
        {
            gaps.Add(new SandboxGap(SandboxCapability.Isolation,
                $"The macOS sandbox runs on arm64 and x64 only, not on {system.Architecture}."));
        }
        if (!system.HasSandboxInit())
        {
            gaps.Add(new SandboxGap(SandboxCapability.Isolation,
                "This macOS has no sandbox_init_with_parameters, which the sandbox applies its profile with."));
        }
        if (!fileExists(launcherPath))
        {
            gaps.Add(new SandboxGap(SandboxCapability.Isolation,
                $"The sandbox launcher is missing; it should be at {launcherPath}."));
        }
        if (policy.ProcessLimit is not null && policy.ProcessAccess != ProcessAccess.None)
        {
            gaps.Add(new SandboxGap(SandboxCapability.ProcessLimit,
                "macOS cannot limit how many processes one sandbox starts: its process limit counts every process of the user."));
        }
        if (policy.TimeLimit is not null && policy.ProcessAccess != ProcessAccess.None)
        {
            gaps.Add(new SandboxGap(SandboxCapability.TimeLimit,
                "macOS cannot stop every process of a run when its time is up: a child can leave the run's process group "
                + "with setsid, which Seatbelt cannot refuse, and keep running."));
        }
        if (policy.MemoryLimitBytes is not null)
        {
            gaps.Add(new SandboxGap(SandboxCapability.MemoryLimit,
                "macOS cannot limit a process's memory: it does not enforce RLIMIT_DATA, and capping the .NET heap alone "
                + "would leave native memory and child processes unlimited."));
        }
        return gaps.Count == 0 ? SandboxSupport.Supported : SandboxSupport.Unsupported(gaps);
    }
}
