using Xunit;

namespace Invoklet.Sandbox.Tests.Processes;

// Not Platform=Independent: a start info copies the environment of the test process.
public sealed class UnavailableSandboxTests
{
    [Fact]
    public void Probe_AnyPolicy_ReportsIsolationGapWithReason()
    {
        // Arrange
        var sut = new UnavailableSandbox("The sandbox for Plan 9 is not built yet.");

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Isolation, gap.Capability);
        Assert.Equal("The sandbox for Plan 9 is not built yet.", gap.Reason);
    }

    [Fact]
    public void Start_UnenforceablePolicy_ThrowsWithoutStartingAnything()
    {
        // Arrange
        var sut = new UnavailableSandbox("not built");
        var startInfo = new SandboxStartInfo("program-that-must-not-start");

        // Act
        // UnavailableSandbox's own start throws InvalidOperationException, so this type shows the probe stopped it first.
        var exception = Record.Exception(() => sut.Start(startInfo, SandboxPolicy.DenyAll));

        // Assert
        var unsupported = Assert.IsType<SandboxUnsupportedException>(exception);
        Assert.Contains("not built", unsupported.Message, StringComparison.Ordinal);
        Assert.False(unsupported.Support.IsSupported);
    }

    [Fact]
    public void Isolates_IsTrue()
    {
        // Arrange
        var sut = new UnavailableSandbox("not built");

        // Act
        var isolates = sut.Isolates;

        // Assert
        Assert.True(isolates);
    }
}
