using Invoklet.Sandbox.Launching;
using Xunit;

namespace Invoklet.Sandbox.Tests.Launcher;

/// <summary>How the host starts the launcher: the launcher gets no environment of its own; the program's goes into the
/// policy and reaches the program only after the launcher has confined itself.</summary>
[Trait("Platform", "Independent")]
public sealed class LauncherProcessTests
{
    [Fact]
    public void CreateStartInfo_StartsTheLauncherWithAnEmptyEnvironment()
    {
        // Arrange
        var startInfo = new SandboxStartInfo("/usr/bin/program");
        startInfo.Environment["LD_PRELOAD"] = "/tmp/evil.so";
        var launcherPolicy = new LauncherPolicy();

        // Act
        var result = LauncherProcess.CreateStartInfo("/opt/launcher", "/usr/bin/program",
            launcherPolicy, startInfo, []);

        // Assert
        Assert.Empty(result.Environment);
        Assert.Equal("/opt/launcher", result.FileName);
        Assert.Equal(["--host", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), "/usr/bin/program"],
            result.ArgumentList.Take(3));
    }

    [Fact]
    public void CreateStartInfo_HandsTheProgramItsEnvironmentThroughThePolicy()
    {
        // Arrange
        var startInfo = new SandboxStartInfo("/usr/bin/program");
        startInfo.Environment.Clear();
        startInfo.Environment["KEPT"] = "a=b";
        startInfo.Environment["DROPPED"] = null;
        var launcherPolicy = new LauncherPolicy();

        // Act
        _ = LauncherProcess.CreateStartInfo("/opt/launcher", "/usr/bin/program", launcherPolicy,
            startInfo, [new("DOTNET_GCHeapHardLimit", "10000000")]);

        // Assert
        Assert.Equal(["DOTNET_GCHeapHardLimit=10000000", "KEPT=a=b"], launcherPolicy.Environment.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Message_IsTheLengthANewlineAndThePolicy()
    {
        // Arrange
        var launcherPolicy = new LauncherPolicy { Version = LauncherPolicy.CurrentVersion };
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(launcherPolicy,
            LauncherPolicyJson.Default.LauncherPolicy);

        // Act
        var result = LauncherProcess.Message(launcherPolicy);

        // Assert
        Assert.Equal([.. System.Text.Encoding.ASCII.GetBytes($"{json.Length}\n"), .. json], result);
    }
}
