using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Invoklet.Sandbox.Launching;
using Invoklet.Sandbox.Linux;
using Invoklet.Sandbox.Probe;
using Invoklet.Sandbox.Tests.Confinement;
using Invoklet.Sandbox.Tests.Infrastructure;
using Invoklet.Sandbox.Tests.Launcher;
using Moq;
using Xunit;

namespace Invoklet.Sandbox.Tests.Linux;

/// <summary>The confinement set against the Linux sandbox, and what only Linux needs: the kernel gaps seccomp closes
/// on older Landlock, the x32 system calls and other processes' /proc files.</summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxConfinementTests : ConfinementTests
{

    private static int KernelAbi => OperatingSystem.IsLinux() ? new LinuxKernel().LandlockAbi() : 0;

    protected override ISandbox CreateSandbox() => CreateSandbox(abi: null);

    /// <summary>The sandbox on this kernel, or on this kernel told it has Landlock <paramref name="abi"/>.</summary>
    private static ISandbox CreateSandbox(int? abi)
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The Linux sandbox runs on Linux only.");
        if (abi is null)
            return new LinuxSandbox(new LinuxKernel(), LauncherFixture.LauncherPath);
        var kernel = new Mock<ILinuxKernel>();
        kernel.SetupGet(item => item.Architecture).Returns(RuntimeInformation.ProcessArchitecture);
        kernel.Setup(item => item.LandlockAbi()).Returns(abi.Value);
        kernel.Setup(item => item.HasSeccompFilter()).Returns(true);
        return new LinuxSandbox(kernel.Object, LauncherFixture.LauncherPath);
    }

    [Fact]
    public async Task SetSid_LeavingTheProcessGroup_IsDenied()
    {
        // Arrange
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.SetSid);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task X32SystemCall_IsDenied()
    {
        // Arrange
        var sut = CreateSandbox();
        Assert.SkipUnless(RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64, "The x32 ABI exists on x64 only.");
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.X32);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task Truncate_LandlockBeforeAbi3_IsDeniedEvenInTheWritableFolder()
    {
        // Arrange
        // Landlock before ABI 3 cannot tell truncation apart, so seccomp refuses the call everywhere.
        var sut = CreateSandbox(abi: 2);
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Granted).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Truncate, fixture.GrantedFile);

        // Assert
        Assert.True(result.WasDenied, result.Output);
        Assert.Equal("granted", await File.ReadAllTextAsync(fixture.GrantedFile, Token));
    }

    [Fact]
    public async Task ChangeMode_WritableFolder_IsDeniedToo()
    {
        // Arrange
        // Landlock does not cover a file's mode, owner, times or attributes, so seccomp refuses them everywhere.
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Granted).Build();
        var before = File.GetUnixFileMode(fixture.GrantedFile);

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.ChangeMode, fixture.GrantedFile);

        // Assert
        Assert.True(result.WasDenied, result.Output);
        Assert.Equal(before, File.GetUnixFileMode(fixture.GrantedFile));
    }

    [Fact]
    public async Task Truncate_WritableFolder_Works()
    {
        // Arrange
        var sut = CreateSandbox();
        Assert.SkipWhen(KernelAbi < 3, "Landlock before ABI 3 refuses truncation everywhere.");
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Granted).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Truncate, fixture.GrantedFile);

        // Assert
        Assert.True(result.Worked, result.Output);
        Assert.Equal(string.Empty, await File.ReadAllTextAsync(fixture.GrantedFile, Token));
    }

    [Fact]
    public async Task Signal_LandlockBeforeAbi6_ProcessOutsideIsStillDenied()
    {
        // Arrange
        // Before ABI 6 Landlock does not scope signals, so seccomp lets a process with no programs signal only itself.
        var sut = CreateSandbox(abi: 5);
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Signal, TestProcessId);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    protected override bool StopsTheRunWhenTheProgramExits => true;

    [Fact]
    public async Task SharedMemory_IsDenied()
    {
        // Arrange
        // System V shared memory is outside Landlock and reaches every segment of the user, X11's MIT-SHM included.
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.SharedMemory);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task SetOwner_LandlockBeforeAbi6_ProcessOutsideIsDenied()
    {
        // Arrange
        // The owner of a descriptor gets SIGIO, or any signal F_SETSIG names, past the kill filter.
        var sut = CreateSandbox(abi: 5);
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.SetOwner, TestProcessId);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task SetOwner_LandlockBeforeAbi6_ItselfWorks()
    {
        // Arrange
        var sut = CreateSandbox(abi: 5);
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.SetOwner, "self");

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Limits_OfAProcessOutsideTheSandbox_IsDenied()
    {
        // Arrange
        // prlimit64 checks only the user, so it could read or set the host's limits.
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Limits, TestProcessId);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task Limits_OfItself_Works()
    {
        // Arrange
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Limits, "0");

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task DatagramPair_IsDenied()
    {
        // Arrange
        // An unconnected datagram socket could send to any Unix socket by path.
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowNetwork().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.DatagramPair);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task StreamPair_Works()
    {
        // Arrange
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.StreamPair);

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Watch_ReadableFolder_IsDenied()
    {
        // Arrange
        // inotify needs only read access to the path, and fanotify can watch a whole mount.
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowRead(fixture.Granted).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Watch, fixture.Granted);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task Signal_ProcessesGranted_ProcessOutsideIsStillDenied()
    {
        // Arrange
        var sut = CreateSandbox();
        Assert.SkipWhen(KernelAbi < 6, "Landlock scopes signals from ABI 6 on.");
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowAnyProcess().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Signal, TestProcessId);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task Read_EnvironmentOfAProcessOutsideTheSandbox_IsDenied()
    {
        // Arrange
        var sut = CreateSandbox();
        // Run as root too: the launcher drops every capability, so root has no way past Landlock's scoping either.
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Read, $"/proc/{Environment.ProcessId}/environ");

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }
}
