using Invoklet.Sandbox.Windows;
using Xunit;

namespace Invoklet.Sandbox.Tests.Windows;

[Trait("Platform", "Independent")]
public sealed class WindowsPolicyMappingTests
{
    private const string Program = @"C:\Program Files\dotnet\dotnet.exe";
    private const string WorkingFolder = @"C:\work";
    private const string TemporaryFolder = @"C:\Temp\invoklet-sandbox-1";

    [Fact]
    public void JobLimits_NoProcessGrant_AllowsOneProcessAndBlocksChildren()
    {
        // Act
        var limits = WindowsJobLimits.For(SandboxPolicy.DenyAll);

        // Assert
        Assert.Equal(1, limits.ActiveProcessLimit);
        Assert.True(limits.ChildProcessesBlocked);
        Assert.Null(limits.JobMemoryLimitBytes);
    }

    [Fact]
    public void JobLimits_AnyProcessWithLimits_KeepsTheProcessLimitAndAddsHeadroomToMemory()
    {
        // Arrange
        var policy = new SandboxPolicyBuilder().AllowAnyProcess().LimitProcesses(4).LimitMemory(100).Build();

        // Act
        var limits = WindowsJobLimits.For(policy);

        // Assert
        Assert.Equal(4, limits.ActiveProcessLimit);
        Assert.False(limits.ChildProcessesBlocked);
        Assert.Equal(100 + WindowsJobLimits.RuntimeHeadroomBytes, limits.JobMemoryLimitBytes);
    }

    [Fact]
    public void Capabilities_NoNetwork_HaveNoNetworkCapability()
    {
        // Act
        var capabilities = WindowsCapabilities.For(SandboxPolicy.DenyAll);

        // Assert
        Assert.DoesNotContain(WindowsCapabilities.InternetClient, capabilities);
        Assert.DoesNotContain(WindowsCapabilities.InternetClientServer, capabilities);
        Assert.DoesNotContain(WindowsCapabilities.PrivateNetworkClientServer, capabilities);
    }

    [Fact]
    public void Capabilities_Any_IncludeRegistryRead()
    {
        // Arrange
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows derives the capability's SID.");

        // Act
        var capabilities = WindowsCapabilities.For(SandboxPolicy.DenyAll);

        // Assert
        Assert.NotNull(WindowsCapabilities.RegistryRead);
        Assert.StartsWith("S-1-15-3-1024-", WindowsCapabilities.RegistryRead, StringComparison.Ordinal);
        Assert.Contains(WindowsCapabilities.RegistryRead, capabilities);
    }

    [Fact]
    public void Capabilities_Network_IncludeInternetClient()
    {
        // Arrange
        var policy = new SandboxPolicyBuilder().AllowNetwork().Build();

        // Act
        var capabilities = WindowsCapabilities.For(policy);

        // Assert
        Assert.Contains(WindowsCapabilities.InternetClient, capabilities);
    }

    [Fact]
    public void Grants_DenyAll_GiveTheProgramTheTemporaryFolderAndPassageThroughTheWorkingFolder()
    {
        // Act
        var grants = WindowsGrants.For(SandboxPolicy.DenyAll, Program, WorkingFolder, TemporaryFolder);

        // Assert
        Assert.Equal(
            [
                new WindowsGrant(Program, WindowsAccess.ReadExecute),
                new WindowsGrant(TemporaryFolder, WindowsAccess.Modify),
                new WindowsGrant(WorkingFolder, WindowsAccess.Traverse),
            ],
            grants);
    }

    [Fact]
    public void Grants_PathGrantedTwice_KeepsTheMostAccess()
    {
        // Arrange
        var policy = new SandboxPolicy([WorkingFolder], [@"c:\WORK"], ProcessAccess.None, [], NetworkAccess.None,
            null, null, null);

        // Act
        var grants = WindowsGrants.For(policy, Program, WorkingFolder, TemporaryFolder);

        // Assert
        var work = Assert.Single(grants, grant => string.Equals(grant.Path, WorkingFolder, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(WindowsAccess.Modify, work.Access);
    }
}
