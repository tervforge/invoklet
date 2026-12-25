namespace Invoklet.Sandbox;

/// <summary>A sandbox was asked to start a process under a policy it cannot enforce here, so it started nothing.</summary>
public sealed class SandboxUnsupportedException : Exception
{
    /// <summary>The exception for the gaps in <paramref name="support"/>.</summary>
    public SandboxUnsupportedException(string sandboxName, SandboxSupport support)
        : base($"The {sandboxName} sandbox cannot enforce this policy here: "
               + string.Join("; ", support.Gaps.Select(gap => $"{gap.Capability}: {gap.Reason}")))
    {
        Support = support;
    }

    /// <summary>What the sandbox could not enforce, and why.</summary>
    public SandboxSupport Support { get; }
}
