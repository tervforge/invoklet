using System.ComponentModel;
using System.Diagnostics;
using Invoklet.Sandbox.Probe;
using Invoklet.Sandbox.Tests.Contract;
using Invoklet.Sandbox.Tests.Infrastructure;
using Xunit;

namespace Invoklet.Sandbox.Tests.Processes;

// Starts real processes: the run without a sandbox must behave exactly as a plain Process does.
[Trait("Category", "Integration")]
public sealed class NoSandboxTests
{
    [Fact]
    public async Task Start_DotnetInfo_MatchesPlainProcess()
    {
        // Arrange
        var sut = new NoSandbox();
        // A plain process gets the whole environment, which dotnet --info prints parts of.
        var startInfo = new SandboxStartInfo(DotnetHost.Executable).PassHostEnvironment();
        startInfo.ArgumentList.Add("--info");
        var expected = await RunPlainAsync(DotnetHost.Executable, "--info");

        // Act
        await using var process = sut.Start(startInfo, SandboxPolicy.DenyAll);
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected.ExitCode, process.ExitCode);
        Assert.Equal(expected.Output, output);
    }

    [Fact]
    public async Task Start_EnvironmentVariable_ReachesProcess()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = new NoSandbox();
        var startInfo = ProbeRunner.StartInfo(fixture.Folder, ProbeProtocol.GetEnv, "INVOKLET_SANDBOX_TEST");
        startInfo.Environment["INVOKLET_SANDBOX_TEST"] = "passed";

        // Act
        var result = await ProbeRunner.RunAsync(sut, SandboxPolicy.DenyAll, startInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith("passed", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_NullEnvironmentValue_LeavesVariableOut()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = new NoSandbox();
        var startInfo = ProbeRunner.StartInfo(fixture.Folder, ProbeProtocol.GetEnv, "PATH");
        startInfo.Environment["PATH"] = null;

        // Act
        var result = await ProbeRunner.RunAsync(sut, SandboxPolicy.DenyAll, startInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith(ProbeProtocol.Unset, result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_WorkingDirectory_IsUsed()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = new NoSandbox();

        // Act
        var result = await ProbeRunner.RunAsync(sut, SandboxPolicy.DenyAll, fixture.Folder,
            TestContext.Current.CancellationToken, ProbeProtocol.Cwd);

        // Assert
        // The process reports its folder with links resolved (/private/var on macOS), so compare it that way.
        var links = new FileSystemLinkResolver();
        var printed = result.Output.Split('\n')[0].Trim();
        Assert.Equal(links.Resolve(fixture.Folder), links.Resolve(printed), ignoreCase: OperatingSystem.IsWindows());
    }

    [Fact]
    public async Task Kill_RunningProcess_EndsIt()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = new NoSandbox();
        await using var process = sut.Start(ProbeRunner.StartInfo(fixture.Folder, ProbeProtocol.Wait), SandboxPolicy.DenyAll);

        // Act
        process.Kill();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.True(process.HasExited);
        Assert.NotEqual(0, process.Id);
    }

    [Fact]
    public void Start_MissingProgram_Throws()
    {
        // Arrange
        using var fixture = new SandboxContractFixture();
        var sut = new NoSandbox();
        var startInfo = new SandboxStartInfo(Path.Combine(fixture.Folder, "no-such-program"));

        // Act
        var exception = Record.Exception(() => sut.Start(startInfo, SandboxPolicy.DenyAll));

        // Assert
        Assert.IsType<Win32Exception>(exception);
    }

    private static async Task<(int ExitCode, string Output)> RunPlainAsync(string program, string argument)
    {
        var startInfo = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true };
        startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo)!;
        var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        return (process.ExitCode, output);
    }
}
