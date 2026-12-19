using Invoklet.Sandbox.Tests.Linux;
using Xunit;

namespace Invoklet.Sandbox.Tests.MacOS;

[Trait("Platform", "Independent")]
public sealed class MacProbeTests
{
    [Fact]
    public void Probe_SystemWithEverything_IsSupported()
    {
        // Arrange
        var sut = new MacProbeFixture().CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, MacProbeFixture.LauncherPath);

        // Assert
        Assert.True(support.IsSupported);
    }

    [Fact]
    public void Probe_NoSandboxInit_ReportsIsolationGap()
    {
        // Arrange
        var fixture = new MacProbeFixture();
        fixture.System.Setup(system => system.HasSandboxInit()).Returns(false);
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, MacProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Isolation, gap.Capability);
        Assert.Contains("sandbox_init", gap.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_UnknownArchitecture_ReportsIsolationGap()
    {
        // Arrange
        var fixture = new MacProbeFixture();
        fixture.System.SetupGet(system => system.Architecture)
            .Returns(System.Runtime.InteropServices.Architecture.Ppc64le);
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, MacProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Contains("Ppc64le", gap.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_LauncherMissing_ReportsIsolationGapWithItsPath()
    {
        // Arrange
        var sut = new MacProbeFixture { LauncherExists = false }.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, MacProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Contains(MacProbeFixture.LauncherPath, gap.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_TimeLimitWithProcessesAllowed_ReportsTimeLimitGap()
    {
        // Arrange
        var sut = new MacProbeFixture().CreateSut();
        var policy = new SandboxPolicyBuilder().AllowAnyProcess().LimitTime(TimeSpan.FromMinutes(1)).Build();

        // Act
        var support = sut.Probe(policy, MacProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.TimeLimit, gap.Capability);
    }

    [Fact]
    public void Probe_TimeLimitWithNoProcesses_IsSupported()
    {
        // Arrange
        var sut = new MacProbeFixture().CreateSut();
        var policy = new SandboxPolicyBuilder().LimitTime(TimeSpan.FromMinutes(1)).Build();

        // Act
        var support = sut.Probe(policy, MacProbeFixture.LauncherPath);

        // Assert
        Assert.True(support.IsSupported);
    }

    [Fact]
    public void Probe_MemoryLimit_ReportsMemoryLimitGap()
    {
        // Arrange
        var sut = new MacProbeFixture().CreateSut();
        var policy = new SandboxPolicyBuilder().LimitMemory(256L * 1024 * 1024).Build();

        // Act
        var support = sut.Probe(policy, MacProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.MemoryLimit, gap.Capability);
    }

    [Theory]
    [InlineData(ProcessAccess.Listed)]
    [InlineData(ProcessAccess.Any)]
    public void Probe_ProcessLimitWithProcessesAllowed_ReportsProcessLimitGap(ProcessAccess processAccess)
    {
        // Arrange
        var sut = new MacProbeFixture().CreateSut();
        var policy = LinuxProbeFixture.Policy(processAccess, processLimit: 4);

        // Act
        var support = sut.Probe(policy, MacProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.ProcessLimit, gap.Capability);
    }
}
