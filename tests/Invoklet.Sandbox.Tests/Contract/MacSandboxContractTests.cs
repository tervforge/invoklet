using Xunit;

namespace Invoklet.Sandbox.Tests.Contract;

/// <summary>The contract against the macOS sandbox, with the launcher the test build publishes beside the module.</summary>
public sealed class MacSandboxContractTests : SandboxContractTests
{
    protected override ISandbox CreateSandbox()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The macOS sandbox runs on macOS only.");
        var sandbox = Sandboxes.ForCurrentOs();
        var support = sandbox.Probe(SandboxPolicy.DenyAll);
        Assert.True(support.IsSupported, string.Join(" ", support.Gaps.Select(gap => gap.Reason)));
        return sandbox;
    }
}
