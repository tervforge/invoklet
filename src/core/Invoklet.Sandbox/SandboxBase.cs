namespace Invoklet.Sandbox;

/// <summary>Probes before every start, so no sandbox can start a process under a policy it cannot enforce.</summary>
internal abstract class SandboxBase : ISandbox
{
    public abstract string Name { get; }

    public abstract bool Isolates { get; }

    public abstract SandboxSupport Probe(SandboxPolicy policy);

    public ISandboxedProcess Start(SandboxStartInfo startInfo, SandboxPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        ArgumentNullException.ThrowIfNull(policy);
        var support = Probe(policy);
        if (!support.IsSupported)
            throw new SandboxUnsupportedException(Name, support);
        return StartSupported(startInfo, policy);
    }

    /// <summary>Starts the process once <see cref="Probe"/> has found the policy enforceable.</summary>
    protected abstract ISandboxedProcess StartSupported(SandboxStartInfo startInfo, SandboxPolicy policy);
}
