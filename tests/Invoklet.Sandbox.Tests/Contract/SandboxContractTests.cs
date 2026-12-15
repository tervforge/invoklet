using System.Net;
using System.Net.Sockets;
using Invoklet.Sandbox.Probe;
using Invoklet.Sandbox.Tests.Infrastructure;
using Xunit;

namespace Invoklet.Sandbox.Tests.Contract;

/// <summary>
/// What every sandbox must do: what the policy grants works, and what it does not grant fails, inside the process and
/// for everything it starts. Each operating system's sandbox runs this set by deriving from it and naming itself in
/// <see cref="CreateSandbox"/>. A sandbox that does not isolate (<see cref="Sandboxes.None"/>) lets everything through,
/// so for it the "denied" cases expect the action to work.
/// </summary>
[Trait("Category", "Integration")]
public abstract class SandboxContractTests
{
    private const long MemoryLimit = 256L * 1024 * 1024;

    protected abstract ISandbox CreateSandbox();

    /// <summary>Why a network grant does not reach the loopback address on this system, or null where it does. Windows
    /// keeps every AppContainer off loopback unless an administrator exempts it.</summary>
    protected virtual string? LoopbackClosedWithNetwork => null;

    /// <summary>Grants the probe's host program: by itself where the sandbox can hold a run to a list of programs, any
    /// process where it cannot (Linux and Windows report a list as a gap).</summary>
    protected virtual SandboxPolicyBuilder GrantProgram(SandboxPolicyBuilder policy) =>
        policy.AllowProgram(DotnetHost.Executable);

    [Fact]
    public async Task Read_GrantedFile_Works()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowRead(fixture.Folder).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Read, fixture.SecretFile);

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Read_FileNotGranted_IsDenied()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Read, fixture.SecretFile);

        // Assert
        Assert.True(sut.Isolates ? result.WasDenied : result.Worked, result.Output);
    }

    [Fact]
    public async Task Write_GrantedFolder_Works()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Folder).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Write, fixture.NewFile);

        // Assert
        Assert.True(result.Worked, result.Output);
        Assert.True(File.Exists(fixture.NewFile));
    }

    [Fact]
    public async Task Write_FolderOnlyReadable_IsDenied()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowRead(fixture.Folder).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Write, fixture.NewFile);

        // Assert
        Assert.True(sut.Isolates ? result.WasDenied : result.Worked, result.Output);
        Assert.Equal(!sut.Isolates, File.Exists(fixture.NewFile));
    }

    [Fact]
    public async Task Exec_GrantedProgram_Works()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = GrantProgram(ProbeRunner.MinimalPolicy()).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Exec, DotnetHost.Executable, "--version");

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Exec_NoProcessGrant_IsDenied()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Exec, DotnetHost.Executable, "--version");

        // Assert
        Assert.True(sut.Isolates ? result.WasDenied : result.Worked, result.Output);
    }

    [Fact]
    public async Task Connect_NetworkGranted_Works()
    {
        // Arrange
        Assert.SkipWhen(LoopbackClosedWithNetwork is not null, LoopbackClosedWithNetwork ?? "");
        using var fixture = new SandboxContractFixture();
        using var listener = StartListener();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowNetwork().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Connect, "127.0.0.1", Port(listener));

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Connect_NoNetworkGrant_IsDeniedEvenOnLoopback()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        using var listener = StartListener();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Connect, "127.0.0.1", Port(listener));

        // Assert
        Assert.True(sut.Isolates ? result.WasDenied : result.Worked, result.Output);
    }

    [Fact]
    public async Task Alloc_WithinMemoryLimit_Works()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().LimitMemory(MemoryLimit).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Alloc, "32");

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Alloc_OverMemoryLimit_IsDenied()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().LimitMemory(MemoryLimit).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Alloc, "384");

        // Assert
        // A runtime that hits the limit may die before it can print, so a sandbox passes with any failure here.
        Assert.True(sut.Isolates ? !result.Worked : result.Worked, result.Output);
    }

    [Fact]
    public async Task Spawn_WithinProcessLimit_Works()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = GrantProgram(ProbeRunner.MinimalPolicy()).LimitProcesses(4).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Spawn, "2");

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Spawn_OverProcessLimit_IsDenied()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = CreateSandbox();
        var policy = GrantProgram(ProbeRunner.MinimalPolicy()).LimitProcesses(4).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Folder, TestContext.Current.CancellationToken,
            ProbeProtocol.Spawn, "8");

        // Assert
        Assert.True(sut.Isolates ? !result.Worked : result.Worked, result.Output);
    }

    private static TcpListener StartListener()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return listener;
    }

    private static string Port(TcpListener listener) =>
        ((IPEndPoint)listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
