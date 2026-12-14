using Invoklet.Sandbox.Launcher.MacOS;
using Invoklet.Sandbox.Launching;
using Xunit;

namespace Invoklet.Sandbox.Tests.MacOS;

[Trait("Platform", "Independent")]
public sealed class SeatbeltProfileTests
{
    private static LauncherPolicy Policy(
        string[]? read = null, string[]? write = null, string[]? execute = null, bool processes = false,
        bool network = false) => new()
        {
            Version = LauncherPolicy.CurrentVersion,
            Read = read ?? [],
            Write = write ?? [],
            Execute = execute ?? ["/usr/bin/true"],
            Processes = processes,
            Network = network,
        };

    [Fact]
    public void Build_AnyPolicy_DeniesByDefault()
    {
        // Act
        var (profile, _) = SeatbeltProfile.Build(Policy());

        // Assert
        Assert.StartsWith("(version 1)\n(deny default)\n", profile.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/Users/me/My \"quoted\" (folder)")]
    [InlineData("/Users/me/Документы; (allow default)")]
    public void Build_PathWithQuotesBracketsOrCyrillic_GoesOnlyIntoParameters(string path)
    {
        // Act
        var (profile, parameters) = SeatbeltProfile.Build(Policy(read: [path], write: [path]));

        // Assert
        Assert.DoesNotContain(path, profile, StringComparison.Ordinal);
        Assert.Equal(["READ_0", path, "WRITE_0", path, "EXEC_0", "/usr/bin/true"], parameters);
        Assert.Contains("(subpath (param \"READ_0\"))", profile, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_AnyPolicy_ListsOnlyTheRootFolderItself()
    {
        // Act
        var (profile, _) = SeatbeltProfile.Build(Policy());

        // Assert
        Assert.Contains("(allow file-read-data (literal \"/\"))", profile, StringComparison.Ordinal);
        Assert.DoesNotContain("(subpath \"/\")", profile, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_ListedFolder_AllowsOnlyItsNames()
    {
        // Arrange
        var policy = Policy();
        policy.List = ["/Users/me/scripts"];

        // Act
        var (profile, parameters) = SeatbeltProfile.Build(policy);

        // Assert
        Assert.Contains("(allow file-read-data (literal (param \"LIST_0\")))", profile, StringComparison.Ordinal);
        Assert.Equal(["LIST_0", "/Users/me/scripts"], parameters.Take(2));
    }

    [Fact]
    public void Build_EmptyList_WritesNoRuleForIt()
    {
        // Act
        var (profile, _) = SeatbeltProfile.Build(Policy());

        // Assert
        Assert.DoesNotContain("READ_", profile, StringComparison.Ordinal);
        Assert.DoesNotContain("WRITE_", profile, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_NoProcesses_AllowsNoForkAndSignalsOnlyItself()
    {
        // Act
        var (profile, _) = SeatbeltProfile.Build(Policy());

        // Assert
        Assert.DoesNotContain("process-fork", profile, StringComparison.Ordinal);
        Assert.Contains("(allow signal (target self))", profile, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_Processes_AllowsForkWithinTheSandbox()
    {
        // Act
        var (profile, _) = SeatbeltProfile.Build(Policy(processes: true));

        // Assert
        Assert.Contains("(allow process-fork)", profile, StringComparison.Ordinal);
        Assert.Contains("(allow signal (target same-sandbox))", profile, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_NoNetwork_AllowsNoSocketsAndNoNetworkServices()
    {
        // Act
        var (profile, _) = SeatbeltProfile.Build(Policy());

        // Assert
        Assert.DoesNotContain("network", profile, StringComparison.Ordinal);
        Assert.DoesNotContain("system-socket", profile, StringComparison.Ordinal);
        Assert.DoesNotContain("com.apple.dnssd.service", profile, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_Network_AllowsIpAndNameLookupOnly()
    {
        // Act
        var (profile, _) = SeatbeltProfile.Build(Policy(network: true));

        // Assert
        Assert.Contains("(allow network-outbound (remote ip \"*:*\"))", profile, StringComparison.Ordinal);
        Assert.Contains("/private/var/run/mDNSResponder", profile, StringComparison.Ordinal);
        Assert.Contains("com.apple.dnssd.service", profile, StringComparison.Ordinal);
    }
}
