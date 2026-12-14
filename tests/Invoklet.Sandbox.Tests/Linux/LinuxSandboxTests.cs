using System.Runtime.Versioning;
using Invoklet.Sandbox.Launching;
using Invoklet.Sandbox.Probe;
using Invoklet.Sandbox.Tests.Infrastructure;
using Xunit;

namespace Invoklet.Sandbox.Tests.Linux;

/// <summary>What the Linux sandbox does beyond the contract every sandbox keeps: the launcher's own checks, the kernel
/// gaps it closes with seccomp, and the ways out of a folder or a process that Landlock alone would leave open.</summary>
[Trait("Category", "Integration")]
[SupportedOSPlatform("linux")]
public sealed class LinuxSandboxTests
{
    public LinuxSandboxTests()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The Linux sandbox runs on Linux only.");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Launcher_PolicyFile_IsDeletedBeforeTheProgramRuns()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var policyFile = fixture.WritePolicy(LinuxSandboxFixture.PolicyFor("/usr/bin/true"));

        // Act
        var (exitCode, errors) = await LinuxSandboxFixture.RunLauncherAsync(Token, policyFile, "/usr/bin/true");

        // Assert
        Assert.True(exitCode == 0, errors);
        Assert.False(File.Exists(policyFile));
    }

    [Fact]
    public async Task Launcher_CorruptPolicy_RefusesToStartAndDeletesIt()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var policyFile = fixture.WritePolicy("{ not json");

        // Act
        var (exitCode, errors) = await LinuxSandboxFixture.RunLauncherAsync(Token, policyFile, "/usr/bin/true");

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.StartsWith(LauncherProtocol.MessagePrefix, errors, StringComparison.Ordinal);
        Assert.False(File.Exists(policyFile));
    }

    [Fact]
    public async Task Launcher_UnknownField_RefusesToStart()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var policyFile = fixture.WritePolicy(
            LinuxSandboxFixture.PolicyFor("/usr/bin/true").Replace("{", "{\"sandbox\":false,", StringComparison.Ordinal));

        // Act
        var (exitCode, errors) = await LinuxSandboxFixture.RunLauncherAsync(Token, policyFile, "/usr/bin/true");

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("sandbox", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Launcher_OtherFormatVersion_RefusesToStart()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var policyFile = fixture.WritePolicy(
            LinuxSandboxFixture.PolicyFor("/usr/bin/true").Replace("\"v\":1", "\"v\":2", StringComparison.Ordinal));

        // Act
        var (exitCode, errors) = await LinuxSandboxFixture.RunLauncherAsync(Token, policyFile, "/usr/bin/true");

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("version 2", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Launcher_MissingPolicyFile_RefusesToStart()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();

        // Act
        var (exitCode, errors) = await LinuxSandboxFixture.RunLauncherAsync(
            Token, Path.Combine(fixture.Root, "missing.json"), "/usr/bin/true");

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("missing.json", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Launcher_RelativePaths_IsAUsageError()
    {
        // Act
        var (exitCode, errors) = await LinuxSandboxFixture.RunLauncherAsync(Token, "policy.json", "true");

        // Assert
        Assert.Equal(LauncherProtocol.UsageExitCode, exitCode);
        Assert.Contains("usage", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Launcher_ProgramMissing_ExitsWithExecFailed()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var missing = Path.Combine(fixture.Root, "no-such-program");
        var policyFile = fixture.WritePolicy(LinuxSandboxFixture.PolicyFor(missing));

        // Act
        var (exitCode, errors) = await LinuxSandboxFixture.RunLauncherAsync(Token, policyFile, missing);

        // Assert
        Assert.Equal(LauncherProtocol.ExecFailedExitCode, exitCode);
        Assert.Contains("no-such-program", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Start_EnvironmentAndWorkingFolder_PassThroughTheLauncher()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().Build();
        var startInfo = ProbeRunner.StartInfo(fixture.Granted, ProbeProtocol.GetEnv, "INVOKLET_TEST");
        startInfo.Environment["INVOKLET_TEST"] = "passed";
        var cwdInfo = ProbeRunner.StartInfo(fixture.Granted, ProbeProtocol.Cwd);

        // Act
        var env = await ProbeRunner.RunAsync(sut, policy, startInfo, Token);
        var cwd = await ProbeRunner.RunAsync(sut, policy, cwdInfo, Token);

        // Assert
        Assert.StartsWith("passed", env.Output, StringComparison.Ordinal);
        Assert.StartsWith(fixture.Granted, cwd.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Threads_NoProcessGrant_StillWork()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Threads);

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task X32SystemCall_IsDenied()
    {
        // Arrange
        Assert.SkipUnless(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture
            == System.Runtime.InteropServices.Architecture.X64, "The x32 ABI exists on x64 only.");
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.X32);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task Rename_OutOfTheWritableFolder_IsDenied()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Granted).AllowRead(fixture.Other).Build();
        var target = Path.Combine(fixture.Other, "moved.txt");

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Rename, fixture.GrantedFile, target);

        // Assert
        Assert.True(result.WasDenied, result.Output);
        Assert.True(File.Exists(fixture.GrantedFile));
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task Rename_ReadOnlyFileIntoTheWritableFolder_IsDenied()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Granted).AllowRead(fixture.Other).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Rename, fixture.OtherFile, Path.Combine(fixture.Granted, "taken.txt"));

        // Assert
        Assert.True(result.WasDenied, result.Output);
        Assert.True(File.Exists(fixture.OtherFile));
    }

    [Fact]
    public async Task Rename_WithinTheWritableFolder_Works()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Granted).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Rename, fixture.GrantedFile, Path.Combine(fixture.Granted, "renamed.txt"));

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Truncate_ReadOnlyFile_IsDenied()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().AllowRead(fixture.Other).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Truncate, fixture.OtherFile);

        // Assert
        Assert.True(result.WasDenied, result.Output);
        Assert.Equal("other", await File.ReadAllTextAsync(fixture.OtherFile, Token));
    }

    [Fact]
    public async Task Truncate_LandlockBeforeAbi3_IsDeniedEvenInTheWritableFolder()
    {
        // Arrange
        // Landlock before ABI 3 cannot tell truncation apart, so seccomp refuses the call everywhere.
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut(abi: 2);
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Granted).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Truncate, fixture.GrantedFile);

        // Assert
        Assert.True(result.WasDenied, result.Output);
        Assert.Equal("granted", await File.ReadAllTextAsync(fixture.GrantedFile, Token));
    }

    [Fact]
    public async Task Truncate_WritableFolder_Works()
    {
        // Arrange
        Assert.SkipWhen(LinuxSandboxFixture.KernelAbi < 3, "Landlock before ABI 3 refuses truncation everywhere.");
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Granted).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Truncate, fixture.GrantedFile);

        // Assert
        Assert.True(result.Worked, result.Output);
        Assert.Equal(string.Empty, await File.ReadAllTextAsync(fixture.GrantedFile, Token));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(5)]
    public async Task Signal_ProcessOutsideTheSandbox_IsDenied(int? abi)
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut(abi);
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Signal, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task Signal_ProcessesGranted_ProcessOutsideTheSandboxIsStillDenied()
    {
        // Arrange
        Assert.SkipWhen(LinuxSandboxFixture.KernelAbi < 6, "Landlock scopes signals from ABI 6 on.");
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().AllowProgram(DotnetHost.Executable).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Signal, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task Read_EnvironmentOfAProcessOutsideTheSandbox_IsDenied()
    {
        // Arrange
        Assert.SkipWhen(LinuxSandboxFixture.RunsAsRoot,
            "Landlock leaves other processes' environ open to root; the README says so.");
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Read, $"/proc/{Environment.ProcessId}/environ");

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task TimeLimit_ProgramRunsLonger_IsKilled()
    {
        // Arrange
        using var fixture = new LinuxSandboxFixture();
        var sut = LinuxSandboxFixture.CreateSut();
        var policy = ProbeRunner.MinimalPolicy().LimitTime(TimeSpan.FromSeconds(2)).Build();
        var startInfo = ProbeRunner.StartInfo(fixture.Granted, ProbeProtocol.Wait);

        // Act
        await using var process = sut.Start(startInfo, policy);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        await process.WaitForExitAsync(timeout.Token);

        // Assert
        Assert.NotEqual(0, process.ExitCode);
    }
}
