using Xunit;

namespace Invoklet.Sandbox.Tests.Contract;

/// <summary>The contract against the Windows sandbox.</summary>
public sealed class WindowsSandboxContractTests : SandboxContractTests
{
    protected override string? LoopbackClosedWithNetwork =>
        "Windows keeps an AppContainer off loopback even with the network granted; only an administrator can exempt one.";

    protected override SandboxPolicyBuilder GrantProgram(SandboxPolicyBuilder policy) => policy.AllowAnyProcess();

    protected override ISandbox CreateSandbox()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows sandbox runs on Windows only.");
        var sandbox = Sandboxes.ForCurrentOs();
        var support = sandbox.Probe(SandboxPolicy.DenyAll);
        Assert.True(support.IsSupported, string.Join(" ", support.Gaps.Select(gap => gap.Reason)));
        return sandbox;
    }
}
