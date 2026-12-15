using Xunit;

namespace Invoklet.Sandbox.Tests.Linux;

[Trait("Platform", "Independent")]
public sealed class LinuxProbeTests
{
    [Fact]
    public void Probe_KernelWithEverything_IsSupported()
    {
        // Arrange
        var fixture = new LinuxProbeFixture();
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, LinuxProbeFixture.LauncherPath);

        // Assert
        Assert.True(support.IsSupported);
    }

    [Fact]
    public void Probe_NoLandlock_ReportsIsolationGapNamingLandlock()
    {
        // Arrange
        var fixture = new LinuxProbeFixture();
        fixture.Kernel.Setup(kernel => kernel.LandlockAbi()).Returns(0);
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, LinuxProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Isolation, gap.Capability);
        Assert.Contains("Landlock", gap.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Probe_OldLandlock_IsSupported(int abi)
    {
        // Arrange
        var fixture = new LinuxProbeFixture();
        fixture.Kernel.Setup(kernel => kernel.LandlockAbi()).Returns(abi);
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, LinuxProbeFixture.LauncherPath);

        // Assert
        Assert.True(support.IsSupported);
    }

    [Fact]
    public void Probe_NoSeccomp_ReportsIsolationGap()
    {
        // Arrange
        var fixture = new LinuxProbeFixture();
        fixture.Kernel.Setup(kernel => kernel.HasSeccompFilter()).Returns(false);
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, LinuxProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Isolation, gap.Capability);
        Assert.Contains("seccomp", gap.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_UnknownArchitecture_ReportsIsolationGap()
    {
        // Arrange
        var fixture = new LinuxProbeFixture();
        fixture.Kernel.SetupGet(kernel => kernel.Architecture).Returns(System.Runtime.InteropServices.Architecture.RiscV64);
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, LinuxProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Contains("RiscV64", gap.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_LauncherMissing_ReportsIsolationGapWithItsPath()
    {
        // Arrange
        var fixture = new LinuxProbeFixture { LauncherExists = false };
        var sut = fixture.CreateSut();

        // Act
        var support = sut.Probe(SandboxPolicy.DenyAll, LinuxProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Isolation, gap.Capability);
        Assert.Contains(LinuxProbeFixture.LauncherPath, gap.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ProcessAccess.Any)]
    public void Probe_ProcessLimitWithProcessesAllowed_ReportsProcessLimitGap(ProcessAccess processAccess)
    {
        // Arrange
        var sut = new LinuxProbeFixture().CreateSut();
        var policy = LinuxProbeFixture.Policy(processAccess, processLimit: 4);

        // Act
        var support = sut.Probe(policy, LinuxProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.ProcessLimit, gap.Capability);
    }

    [Theory]
    [InlineData(ProcessAccess.Any)]
    public void Probe_MemoryLimitWithProcessesAllowed_ReportsMemoryLimitGap(ProcessAccess processAccess)
    {
        // Arrange
        var sut = new LinuxProbeFixture().CreateSut();
        var policy = LinuxProbeFixture.Policy(processAccess, memoryLimit: 64L * 1024 * 1024);

        // Act
        var support = sut.Probe(policy, LinuxProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.MemoryLimit, gap.Capability);
    }

    [Fact]
    public void Probe_MemoryLimitWithNoProcesses_ReportsMemoryLimitGapNamingSharedMemory()
    {
        // Arrange
        // RLIMIT_DATA does not count MAP_SHARED memory, so even one process can go past it.
        var sut = new LinuxProbeFixture().CreateSut();
        var policy = LinuxProbeFixture.Policy(ProcessAccess.None, memoryLimit: 64L * 1024 * 1024);

        // Act
        var support = sut.Probe(policy, LinuxProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.MemoryLimit, gap.Capability);
        Assert.Contains("MAP_SHARED", gap.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, ProcessAccess.Any)]
    [InlineData(5, ProcessAccess.Any)]
    public void Probe_ProcessesBeforeLandlockAbi6_ReportsProcessesGap(int abi, ProcessAccess processAccess)
    {
        // Arrange
        // Before ABI 6 Landlock does not scope signals, so a started program could signal the host.
        var fixture = new LinuxProbeFixture();
        fixture.Kernel.Setup(kernel => kernel.LandlockAbi()).Returns(abi);
        var sut = fixture.CreateSut();
        var policy = LinuxProbeFixture.Policy(processAccess);

        // Act
        var support = sut.Probe(policy, LinuxProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Processes, gap.Capability);
    }

    [Fact]
    public void Probe_ListedPrograms_ReportsProcessesGapNamingTheLoader()
    {
        // Arrange
        // The loader has to be runnable, and it runs any program the sandbox may read.
        var sut = new LinuxProbeFixture().CreateSut();
        var policy = LinuxProbeFixture.Policy(ProcessAccess.Listed);

        // Act
        var support = sut.Probe(policy, LinuxProbeFixture.LauncherPath);

        // Assert
        var gap = Assert.Single(support.Gaps);
        Assert.Equal(SandboxCapability.Processes, gap.Capability);
        Assert.Contains("loader", gap.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Probe_ProcessesFromLandlockAbi6_IsSupported()
    {
        // Arrange
        var sut = new LinuxProbeFixture().CreateSut();
        var policy = LinuxProbeFixture.Policy(ProcessAccess.Any);

        // Act
        var support = sut.Probe(policy, LinuxProbeFixture.LauncherPath);

        // Assert
        Assert.True(support.IsSupported);
    }

    [Fact]
    public void Probe_ProcessLimitWithNoProcesses_IsSupported()
    {
        // Arrange
        var sut = new LinuxProbeFixture().CreateSut();
        var policy = LinuxProbeFixture.Policy(ProcessAccess.None, processLimit: 4);

        // Act
        var support = sut.Probe(policy, LinuxProbeFixture.LauncherPath);

        // Assert
        Assert.True(support.IsSupported);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 3)]
    [InlineData(6, 6)]
    [InlineData(7, 6)]
    public void UsableAbi_KernelAbi_IsCappedAtNewestKnown(int kernelAbi, int expected)
    {
        // Arrange
        var fixture = new LinuxProbeFixture();
        fixture.Kernel.Setup(kernel => kernel.LandlockAbi()).Returns(kernelAbi);
        var sut = fixture.CreateSut();

        // Act
        var abi = sut.UsableAbi();

        // Assert
        Assert.Equal(expected, abi);
    }
}
