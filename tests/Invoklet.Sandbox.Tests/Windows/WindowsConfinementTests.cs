using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using Invoklet.Sandbox.Probe;
using Invoklet.Sandbox.Tests.Confinement;
using Invoklet.Sandbox.Tests.Infrastructure;
using Invoklet.Sandbox.Windows;
using Xunit;

namespace Invoklet.Sandbox.Tests.Windows;

/// <summary>The confinement set against the Windows sandbox, and what only Windows needs: grants that go away after a
/// run, cleanup after a run that died, and the job object's limits with any program allowed.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsConfinementTests : ConfinementTests
{
    protected override bool HasPosixCalls => false;

    protected override ISandbox CreateSandbox()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The Windows sandbox runs on Windows only.");
        return Sandboxes.ForCurrentOs();
    }

    [Fact]
    public async Task Run_AfterDispose_LeavesTheAccessListsAsTheyWere()
    {
        // Arrange
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var before = AccessList(fixture.Root);
        var policy = ProbeRunner.MinimalPolicy().AllowRead(fixture.Other).AllowWrite(fixture.Granted).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Root, Token,
            ProbeProtocol.Write, Path.Combine(fixture.Granted, "new.txt"));

        // Assert
        Assert.True(result.Worked, result.Output);
        Assert.Equal(before, AccessList(fixture.Root));
        // SDDL writes ALL APPLICATION PACKAGES as AC, so any S-1-15-2- left is an AppContainer of a run.
        Assert.DoesNotContain("S-1-15-2-", AccessList(fixture.Granted), StringComparison.Ordinal);
        Assert.DoesNotContain("S-1-15-2-", AccessList(fixture.Other), StringComparison.Ordinal);
    }

    [Fact]
    public void SweepOrphans_JournalOfADeadRun_RemovesItsGrantsAndProfile()
    {
        // Arrange
        CreateSandbox();
        using var fixture = new ConfinementFixture();
        var journals = Directory.CreateTempSubdirectory("invoklet-sandbox-journals-").FullName;
        var before = AccessList(fixture.Granted);
        var name = AppContainerProfile.NewName("Invoklet.Sandbox.Test");
        var runFolder = Directory.CreateTempSubdirectory(JournalEntry.TemporaryFolderPrefix).FullName;
        using (var profile = AppContainerProfile.Create(name))
        {
            WindowsAcl.Grant(new WindowsGrant(fixture.Granted, WindowsAccess.Modify), profile.Sid);
            var entry = new JournalEntry(name, profile.Sid.Value, runFolder, [fixture.Granted]);
            GrantJournal.Open(journals, entry).Abandon();
        }
        var sut = new WindowsSandbox(new WindowsSystem(), "Invoklet.Sandbox.Test", journals);

        // Act
        sut.SweepOrphans();

        // Assert
        Assert.Equal(before, AccessList(fixture.Granted));
        Assert.False(Directory.Exists(runFolder));
        Assert.Empty(Directory.GetFiles(journals));
        Directory.Delete(journals);
    }

    [Fact]
    public void SweepOrphans_JournalNamingAFolderOfAnotherKind_LeavesEverythingAlone()
    {
        // Arrange
        CreateSandbox();
        using var fixture = new ConfinementFixture();
        var journals = Directory.CreateTempSubdirectory("invoklet-sandbox-journals-").FullName;
        var name = AppContainerProfile.NewName("Invoklet.Sandbox.Test");
        using (var profile = AppContainerProfile.Create(name))
        {
            var entry = new JournalEntry(name, profile.Sid.Value, fixture.Other, []);
            GrantJournal.Open(journals, entry).Abandon();
        }
        var sut = new WindowsSandbox(new WindowsSystem(), "Invoklet.Sandbox.Test", journals);

        // Act
        sut.SweepOrphans();

        // Assert
        Assert.True(File.Exists(fixture.OtherFile));
        Assert.Single(Directory.GetFiles(journals));
        AppContainerProfile.Delete(name);
        Directory.Delete(journals, recursive: true);
    }

    [Fact]
    public void SweepOrphans_JournalWithAnotherSid_LeavesEverythingAlone()
    {
        // Arrange
        CreateSandbox();
        var journals = Directory.CreateTempSubdirectory("invoklet-sandbox-journals-").FullName;
        var runFolder = Directory.CreateTempSubdirectory(JournalEntry.TemporaryFolderPrefix).FullName;
        var name = AppContainerProfile.NewName("Invoklet.Sandbox.Test");
        var other = AppContainerProfile.SidOf(AppContainerProfile.NewName("Invoklet.Sandbox.Test"));
        GrantJournal.Open(journals, new JournalEntry(name, other.Value, runFolder, [])).Abandon();
        var sut = new WindowsSandbox(new WindowsSystem(), "Invoklet.Sandbox.Test", journals);

        // Act
        sut.SweepOrphans();

        // Assert
        Assert.True(Directory.Exists(runFolder));
        Assert.Single(Directory.GetFiles(journals));
        Directory.Delete(runFolder);
        Directory.Delete(journals, recursive: true);
    }

    [Fact]
    public async Task Exec_AnyProcessGranted_Works()
    {
        // Arrange
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowAnyProcess().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Exec, DotnetHost.Executable, "--version");

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Spawn_WithinProcessLimit_Works()
    {
        // Arrange
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowAnyProcess().LimitProcesses(4).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Spawn, "2");

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Spawn_OverProcessLimit_Fails()
    {
        // Arrange
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowAnyProcess().LimitProcesses(4).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Spawn, "8");

        // Assert
        Assert.False(result.Worked, result.Output);
    }

    [Theory]
    [InlineData("run.bat")]
    [InlineData("run.CMD")]
    public void ResolveProgram_BatchFile_Throws(string name)
    {
        // Arrange
        CreateSandbox();
        using var fixture = new ConfinementFixture();
        var script = Path.Combine(fixture.Granted, name);
        File.WriteAllText(script, "@echo off");
        var startInfo = new SandboxStartInfo(script);

        // Act
        var error = Record.Exception(() => WindowsSandbox.ResolveProgram(startInfo));

        // Assert
        Assert.IsType<SandboxPolicyException>(error);
    }

    [Fact]
    public async Task Read_UserProfileFile_IsDenied()
    {
        // Arrange
        var sut = CreateSandbox();
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".invoklet-sandbox-test");
        await File.WriteAllTextAsync(file, "home", Token);
        try
        {
            using var fixture = new ConfinementFixture();
            var policy = ProbeRunner.MinimalPolicy().Build();

            // Act
            var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Read, file);

            // Assert
            Assert.True(result.WasDenied, result.Output);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Connect_NetworkGranted_ReachesTheInternet()
    {
        // Arrange
        var sut = CreateSandbox();
        Assert.SkipUnless(await HasInternetAsync(), "This machine cannot reach the internet itself.");
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowNetwork().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Connect, "github.com", "443");

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Connect_NoNetworkGrant_InternetIsDenied()
    {
        // Arrange
        var sut = CreateSandbox();
        Assert.SkipUnless(await HasInternetAsync(), "This machine cannot reach the internet itself.");
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Connect, "github.com", "443");

        // Assert
        Assert.False(result.Worked, result.Output);
    }

    /// <summary>The folder's access entries as SDDL, without the auto-inherited mark (AI) on the list: Windows sets it
    /// whenever a list is written back, so it says that the list was written, not who may do what.</summary>
    private static string AccessList(string path)
    {
        var sddl = new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorSddlForm(
            AccessControlSections.Access);
        var aces = sddl.IndexOf('(', StringComparison.Ordinal);
        var header = aces < 0 ? sddl : sddl[..aces];
        return header.Replace("AI", "", StringComparison.Ordinal) + (aces < 0 ? "" : sddl[aces..]);
    }

    private static async Task<bool> HasInternetAsync()
    {
        try
        {
            using var client = new TcpClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await client.ConnectAsync("github.com", 443, timeout.Token);
            return true;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException)
        {
            return false;
        }
    }
}
