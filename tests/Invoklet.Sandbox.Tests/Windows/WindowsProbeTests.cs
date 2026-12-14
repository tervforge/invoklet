using Invoklet.Sandbox.Windows;
using Xunit;

namespace Invoklet.Sandbox.Tests.Windows;

[Trait("Platform", "Independent")]
public sealed class WindowsProbeTests
{
    [Fact]
    public void Probe_SystemWithEverything_IsSupported()
    {
        // Arrange
        var sut = new WindowsProbeFixture().CreateSut();
        var policy = new SandboxPolicyBuilder().AllowAnyProcess().AllowNetwork().LimitProcesses(2).Build();

        // Act
        var support = sut.Probe(policy);

        // Assert
        Assert.True(support.IsSupported);
    }

    [Fact]
    public void Probe_OldBuild_ReportsIsolationGap()
    {
        // Arrange
        var fixture = new WindowsProbeFixture();
        fixture.System.SetupGet(system => system.BuildNumber).Returns(WindowsProbe.MinimumBuild - 1);
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Isolation, gap.Capability);
        Assert.Contains("1809", gap.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_NoAppContainerProfiles_ReportsIsolationGap()
    {
        // Arrange
        var fixture = new WindowsProbeFixture();
        fixture.System.Setup(system => system.HasAppContainerProfiles()).Returns(false);
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Isolation, gap.Capability);
        Assert.Contains("CreateAppContainerProfile", gap.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_ListedPrograms_ReportsProcessesGap()
    {
        // Arrange
        var sut = new WindowsProbeFixture().CreateSut();
        var policy = new SandboxPolicyBuilder().AllowProgram(Environment.ProcessPath!).Build();

        // Act
        var support = sut.Probe(policy);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Processes, gap.Capability);
    }
}
