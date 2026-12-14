using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Linux;

/// <summary>Whether this kernel and the launcher can enforce a policy, before anything starts.</summary>
internal sealed class LinuxProbe(ILinuxKernel kernel, Func<string, bool> fileExists)
{
    /// <summary>The newest Landlock ABI whose rights the launcher knows; a newer kernel is used at this level.</summary>
    public const int NewestKnownAbi = 6;

    /// <summary>The Landlock ABI to confine with: the kernel's, capped at what the launcher knows; 0 when there is none.</summary>
    public int UsableAbi() => Math.Min(kernel.LandlockAbi(), NewestKnownAbi);

    public SandboxSupport Probe(SandboxPolicy policy, string launcherPath)
    {
        var gaps = new List<SandboxGap>();
        if (kernel.Architecture is not (Architecture.X64 or Architecture.Arm64))
        {
            gaps.Add(new SandboxGap(SandboxCapability.Isolation,
                $"The Linux sandbox runs on x64 and arm64 only, not on {kernel.Architecture}."));
        }
        if (kernel.LandlockAbi() < 1)
        {
            gaps.Add(new SandboxGap(SandboxCapability.Isolation,
                "Landlock is not available: it needs Linux 5.13 or newer with Landlock turned on (CONFIG_SECURITY_LANDLOCK, "
                + "and landlock in the lsm= boot parameter)."));
        }
        if (!kernel.HasSeccompFilter())
        {
            gaps.Add(new SandboxGap(SandboxCapability.Isolation,
                "The kernel takes no seccomp filters (CONFIG_SECCOMP_FILTER is off)."));
        }
        if (!fileExists(launcherPath))
        {
            gaps.Add(new SandboxGap(SandboxCapability.Isolation,
                $"The sandbox launcher is missing; it should be at {launcherPath}."));
        }
        if (policy.ProcessLimit is not null && policy.ProcessAccess != ProcessAccess.None)
        {
            gaps.Add(new SandboxGap(SandboxCapability.ProcessLimit,
                "Linux cannot limit how many processes a sandbox starts without cgroups, which the sandbox does not use yet."));
        }
        if (policy.MemoryLimitBytes is not null && policy.ProcessAccess != ProcessAccess.None)
        {
            gaps.Add(new SandboxGap(SandboxCapability.MemoryLimit,
                "Linux limits memory per process without cgroups (RLIMIT_DATA), so each started program gets the whole "
                + "limit again; the sandbox does not use cgroups yet."));
        }
        return gaps.Count == 0 ? SandboxSupport.Supported : SandboxSupport.Unsupported(gaps);
    }
}
