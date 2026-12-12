using Xunit;

namespace Invoklet.Sandbox.Tests.Processes;

[Trait("Platform", "Independent")]
public sealed class SandboxSupportTests
{
    [Fact]
    public void Supported_HasNoGaps()
    {
        // Arrange
        var sut = SandboxSupport.Supported;

        // Act
        var isSupported = sut.IsSupported;

        // Assert
        Assert.True(isSupported);
        Assert.Empty(sut.Gaps);
    }

    [Fact]
    public void Unsupported_Gaps_AreListedInOrder()
    {
        // Arrange
        var network = new SandboxGap(SandboxCapability.Network, "no seccomp");
        var files = new SandboxGap(SandboxCapability.ReadFiles, "no Landlock ABI 3");

        // Act
        var sut = SandboxSupport.Unsupported(network, files);

        // Assert
        Assert.False(sut.IsSupported);
        Assert.Equal([network, files], sut.Gaps);
    }

    [Fact]
    public void Unsupported_NoGaps_Throws()
    {
        // Arrange
        SandboxGap[] gaps = [];

        // Act
        var exception = Record.Exception(() => SandboxSupport.Unsupported(gaps));

        // Assert
        Assert.IsType<ArgumentException>(exception);
    }
}
