namespace Invoklet.Sandbox;

/// <summary>The sandbox of an operating system it is not built for yet: it says why and starts nothing.</summary>
internal sealed class UnavailableSandbox(string reason) : SandboxBase
{
    public override string Name => "unavailable";

    public override bool Isolates => true;

    public override SandboxSupport Probe(SandboxPolicy policy) =>
        SandboxSupport.Unsupported(new SandboxGap(SandboxCapability.Isolation, reason));

    protected override ISandboxedProcess StartSupported(SandboxStartInfo startInfo, SandboxPolicy policy) =>
        throw new InvalidOperationException("An unavailable sandbox never finds a policy enforceable.");
}
