using Xunit;

namespace Invoklet.Sandbox.Tests.Processes;

// Not Platform=Independent: ForCurrentOs names the operating system it runs on.
public sealed class SandboxesTests
{
    [Fact]
    public void None_DoesNotIsolateAndAcceptsAnyPolicy()
    {
        // Arrange
        var sut = Sandboxes.None;

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll);

        // Assert
        Assert.False(sut.Isolates);
        Assert.True(support.IsSupported);
    }

    [Fact]
    public void ForCurrentOs_BeforeAnyOsIsBuilt_RefusesWithReason()
    {
        // Arrange
        var sut = Sandboxes.ForCurrentOs();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll);

        // Assert
        Assert.True(sut.Isolates);
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Isolation, gap.Capability);
        Assert.Contains("not built yet", gap.Reason, StringComparison.Ordinal);
    }
}
