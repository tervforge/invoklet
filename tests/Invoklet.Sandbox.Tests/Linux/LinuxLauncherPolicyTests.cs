using Invoklet.Sandbox.Launching;
using Invoklet.Sandbox.Linux;
using Xunit;

namespace Invoklet.Sandbox.Tests.Linux;

[Trait("Platform", "Independent")]
public sealed class LinuxLauncherPolicyTests
{
    private const string Program = "/usr/bin/python3";
    private const string Loader = "/lib64/ld-linux-x86-64.so.2";

    [Fact]
    public void Create_DenyAll_GrantsOnlyTheBaseProfileAndTheProgram()
    {
        // Act
        var result = LinuxLauncherPolicy.Create(SandboxPolicy.DenyAll, Program, 6, [Loader]);

        // Assert
        Assert.Equal(LauncherPolicy.CurrentVersion, result.Version);
        Assert.Equal(6, result.LandlockAbi);
        Assert.Equal(LinuxBaseProfile.Read, result.Read);
        Assert.Equal(LinuxBaseProfile.Write, result.Write);
        Assert.Equal([Loader, Program], result.Execute);
        Assert.False(result.Processes);
        Assert.False(result.Network);
        Assert.Null(result.DataLimitBytes);
    }

    [Fact]
    public void Create_ReadAndWritePaths_AreAddedAfterTheBaseProfile()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(read: ["/data/in"], write: ["/data/out"]);

        // Act
        var result = LinuxLauncherPolicy.Create(policy, Program, 6, []);

        // Assert
        Assert.Equal([.. LinuxBaseProfile.Read, "/data/in"], result.Read);
        Assert.Equal([.. LinuxBaseProfile.Write, "/data/out"], result.Write);
    }

    [Fact]
    public void Create_Network_AddsNameLookupFilesAndTurnsSocketsOn()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(network: NetworkAccess.All);

        // Act
        var result = LinuxLauncherPolicy.Create(policy, Program, 6, []);

        // Assert
        Assert.True(result.Network);
        Assert.Contains("/etc/resolv.conf", result.Read);
        Assert.Contains("/etc/ssl", result.Read);
    }

    [Fact]
    public void Create_ListedPrograms_MayRunTheProgramsOnly()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(ProcessAccess.Listed, read: ["/data"], programs: ["/usr/bin/git"]);

        // Act
        var result = LinuxLauncherPolicy.Create(policy, Program, 6, [Loader]);

        // Assert
        Assert.True(result.Processes);
        Assert.Equal([Loader, Program, "/usr/bin/git"], result.Execute);
    }

    [Fact]
    public void Create_AnyProcess_MayRunWhatItMayRead()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(ProcessAccess.Any, read: ["/data"]);

        // Act
        var result = LinuxLauncherPolicy.Create(policy, Program, 6, [Loader]);

        // Assert
        Assert.True(result.Processes);
        Assert.Contains("/data", result.Execute);
        Assert.Contains("/usr/lib", result.Execute);
        Assert.DoesNotContain("/etc/ssl", result.Execute);
    }

    [Fact]
    public void Create_DuplicatePaths_AreListedOnce()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(ProcessAccess.Listed, read: ["/usr/lib"], programs: [Program]);

        // Act
        var result = LinuxLauncherPolicy.Create(policy, Program, 6, []);

        // Assert
        Assert.Single(result.Read, path => path == "/usr/lib");
        Assert.Single(result.Execute, path => path == Program);
    }

    [Fact]
    public void Create_MemoryLimit_LeavesRuntimeHeadroomInTheDataLimit()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(memoryLimit: 100);

        // Act
        var result = LinuxLauncherPolicy.Create(policy, Program, 6, []);

        // Assert
        Assert.Equal(100 + LinuxLauncherPolicy.RuntimeHeadroomBytes, result.DataLimitBytes);
    }

    [Fact]
    public void MemoryEnvironment_MemoryLimit_SetsTheHeapLimitInHex()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(memoryLimit: 256L * 1024 * 1024);

        // Act
        var result = LinuxLauncherPolicy.MemoryEnvironment(policy);

        // Assert
        var variable = Assert.Single(result);
        Assert.Equal("DOTNET_GCHeapHardLimit", variable.Key);
        Assert.Equal("10000000", variable.Value);
    }

    [Fact]
    public void MemoryEnvironment_NoMemoryLimit_SetsNothing()
    {
        // Act
        var result = LinuxLauncherPolicy.MemoryEnvironment(SandboxPolicy.DenyAll);

        // Assert
        Assert.Empty(result);
    }
}
