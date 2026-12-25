namespace Invoklet.Sandbox.Tests.Contract;

/// <summary>The contract against the run without a sandbox, where every case works.</summary>
public sealed class NoSandboxContractTests : SandboxContractTests
{
    protected override ISandbox CreateSandbox() => Sandboxes.None;
}
