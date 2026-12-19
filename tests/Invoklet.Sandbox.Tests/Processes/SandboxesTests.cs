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
    public void ForCurrentOs_OnLinux_IsTheLinuxSandbox()
    {
        // Arrange
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Linux only.");

        // Act
        var sut = Sandboxes.ForCurrentOs();

        // Assert
        Assert.Equal("linux", sut.Name);
        Assert.True(sut.Isolates);
    }

    [Fact]
    public void ForCurrentOs_OnMacOs_IsTheMacOsSandbox()
    {
        // Arrange
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "macOS only.");

        // Act
        var sut = Sandboxes.ForCurrentOs();

        // Assert
        Assert.Equal("macos", sut.Name);
        Assert.True(sut.Isolates);
    }

    [Fact]
    public void ForCurrentOs_OnWindows_IsTheWindowsSandbox()
    {
        // Arrange
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only.");

        // Act
        var sut = Sandboxes.ForCurrentOs();

        // Assert
        Assert.Equal("windows", sut.Name);
        Assert.True(sut.Isolates);
    }

    [Fact]
    public void ForCurrentOs_OnOsNotBuiltYet_RefusesWithReason()
    {
        // Arrange
        Assert.SkipWhen(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsWindows(),
            "The sandbox for this OS is built.");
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
