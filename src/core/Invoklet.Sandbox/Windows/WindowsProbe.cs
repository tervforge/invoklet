namespace Invoklet.Sandbox.Windows;

/// <summary>Whether this Windows can enforce a policy, before anything starts.</summary>
internal sealed class WindowsProbe(IWindowsSystem system)
{
    /// <summary>Windows 10 1809 and Windows Server 2019: AppContainer, nested job objects and the child process
    /// policy all work from this build on.</summary>
    public const int MinimumBuild = 17763;

    public SandboxSupport Probe(SandboxPolicy policy)
    {
        var gaps = new List<SandboxGap>();
        if (system.BuildNumber < MinimumBuild)
        {
            gaps.Add(new SandboxGap(SandboxCapability.Isolation,
                $"The Windows sandbox needs Windows 10 1809 or Windows Server 2019 (build {MinimumBuild}) or later; this is build {system.BuildNumber}."));
        }
        if (!system.HasAppContainerProfiles())
        {
            gaps.Add(new SandboxGap(SandboxCapability.Isolation,
                "This Windows has no CreateAppContainerProfile in userenv.dll, which the sandbox makes its AppContainer with."));
        }
        if (policy.ProcessAccess == ProcessAccess.Listed)
        {
            gaps.Add(new SandboxGap(SandboxCapability.Processes,
                "Windows cannot limit which programs a sandboxed process starts: it allows either no child processes or any program the process can read."));
        }
        return gaps.Count == 0 ? SandboxSupport.Supported : SandboxSupport.Unsupported(gaps);
    }
}
