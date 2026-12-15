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
        if (policy.MemoryLimitBytes is not null)
        {
            gaps.Add(new SandboxGap(SandboxCapability.MemoryLimit,
                "Linux cannot hold a process to a memory limit without cgroups, which the sandbox does not use yet: "
                + "RLIMIT_DATA does not count shared memory (mmap with MAP_SHARED, memfd, /dev/shm), and each started "
                + "program gets the whole limit again."));
        }
        if (policy.ProcessAccess == ProcessAccess.Listed)
        {
            gaps.Add(new SandboxGap(SandboxCapability.Processes,
                "Linux cannot hold a sandbox to a list of programs: Landlock has to let it run the dynamic loader, and "
                + "the loader runs any program the sandbox may read. Allow any process, or none."));
        }
        if (policy.ProcessAccess != ProcessAccess.None && kernel.LandlockAbi() is >= 1 and < 6)
        {
            gaps.Add(new SandboxGap(SandboxCapability.Processes,
                "Before Landlock ABI 6 (Linux 6.12) a sandbox that may start programs can signal any process of the "
                + "same user, the host included."));
        }
        return gaps.Count == 0 ? SandboxSupport.Supported : SandboxSupport.Unsupported(gaps);
    }
}
