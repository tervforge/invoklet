using Xunit;

namespace Invoklet.Sandbox.Tests.Contract;

/// <summary>The contract against the Linux sandbox, with the launcher the test build publishes beside the module.</summary>
public sealed class LinuxSandboxContractTests : SandboxContractTests
{
    protected override SandboxPolicyBuilder GrantProgram(SandboxPolicyBuilder policy) => policy.AllowAnyProcess();

    protected override ISandbox CreateSandbox()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The Linux sandbox runs on Linux only.");
        var sandbox = Sandboxes.ForCurrentOs();
        var support = sandbox.Probe(SandboxPolicy.DenyAll);
        Assert.True(support.IsSupported, string.Join(" ", support.Gaps.Select(gap => gap.Reason)));
        return sandbox;
    }
}
