using Invoklet.Sandbox.MacOS;
using Invoklet.Sandbox.Tests.Linux;
using Xunit;

namespace Invoklet.Sandbox.Tests.MacOS;

[Trait("Platform", "Independent")]
public sealed class MacLauncherPolicyTests
{
    private const string Program = "/usr/local/share/dotnet/dotnet";

    [Fact]
    public void Create_DenyAll_GrantsOnlyTheBaseProfileAndTheProgram()
    {
        // Act
        var result = MacLauncherPolicy.Create(SandboxPolicy.DenyAll, Program);

        // Assert
        Assert.Equal(MacBaseProfile.Read, result.Read);
        Assert.Equal(MacBaseProfile.Write, result.Write);
        Assert.Equal([Program], result.Execute);
        Assert.False(result.Processes);
        Assert.False(result.Network);
    }

    [Fact]
    public void Create_WorkingFolder_IsListedButNotRead()
    {
        // Arrange
        const string folder = "/private/var/folders/xy/scripts";

        // Act
        var result = MacLauncherPolicy.Create(SandboxPolicy.DenyAll, Program, folder);

        // Assert
        Assert.Equal([folder], result.List);
        Assert.DoesNotContain(folder, result.Read);
    }

    [Fact]
    public void Create_MemoryLimit_SetsNoDataLimit()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(memoryLimit: 100);

        // Act
        var result = MacLauncherPolicy.Create(policy, Program);

        // Assert
        Assert.Null(result.DataLimitBytes);
    }

    [Fact]
    public void Create_Network_AddsNameLookupFiles()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(network: NetworkAccess.All);

        // Act
        var result = MacLauncherPolicy.Create(policy, Program);

        // Assert
        Assert.True(result.Network);
        Assert.Contains("/private/etc/hosts", result.Read);
    }

    [Fact]
    public void Create_ListedPrograms_MayRunTheProgramsOnly()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(ProcessAccess.Listed, read: ["/data"], programs: ["/usr/bin/git"]);

        // Act
        var result = MacLauncherPolicy.Create(policy, Program);

        // Assert
        Assert.True(result.Processes);
        Assert.Equal([Program, "/usr/bin/git"], result.Execute);
    }

    [Fact]
    public void Create_AnyProcess_MayRunSystemProgramsAndWhatItMayRead()
    {
        // Arrange
        var policy = LinuxProbeFixture.Policy(ProcessAccess.Any, read: ["/data"]);

        // Act
        var result = MacLauncherPolicy.Create(policy, Program);

        // Assert
        Assert.Contains("/usr/bin", result.Execute);
        Assert.Contains("/data", result.Execute);
    }
}
