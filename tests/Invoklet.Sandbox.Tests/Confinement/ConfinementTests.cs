using Invoklet.Sandbox.Probe;
using Invoklet.Sandbox.Tests.Infrastructure;
using Xunit;

namespace Invoklet.Sandbox.Tests.Confinement;

/// <summary>
/// What every isolating sandbox must also do beyond the contract: pass the environment and working folder through, keep
/// threads working, and close the ways out of a folder or a process that a plain read and write rule would leave open.
/// Each system derives one class from it.
/// </summary>
[Trait("Category", "Integration")]
public abstract class ConfinementTests
{
    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The sandbox under test; skips the test where it does not run.</summary>
    protected abstract ISandbox CreateSandbox();

    /// <summary>Whether the probe can make the POSIX calls truncate and kill here; false on Windows.</summary>
    protected virtual bool HasPosixCalls => true;

    protected static string TestProcessId => Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Start_EnvironmentAndWorkingFolder_PassThrough()
    {
        // Arrange
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().Build();
        var envInfo = ProbeRunner.StartInfo(fixture.Granted, ProbeProtocol.GetEnv, "INVOKLET_TEST");
        envInfo.Environment["INVOKLET_TEST"] = "passed";
        var cwdInfo = ProbeRunner.StartInfo(fixture.Granted, ProbeProtocol.Cwd);

        // Act
        var env = await ProbeRunner.RunAsync(sut, policy, envInfo, Token);
        var cwd = await ProbeRunner.RunAsync(sut, policy, cwdInfo, Token);

        // Assert
        Assert.StartsWith("passed", env.Output, StringComparison.Ordinal);
        Assert.StartsWith(fixture.Granted, cwd.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Threads_NoProcessGrant_StillWork()
    {
        // Arrange
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Threads);

        // Assert
        Assert.True(result.Worked, result.Output);
    }

    [Fact]
    public async Task Rename_OutOfTheWritableFolder_IsDenied()
    {
        // Arrange
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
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
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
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
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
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
        Assert.SkipUnless(HasPosixCalls, "The probe truncates with the POSIX call, which this system does not have.");
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowRead(fixture.Other).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Truncate, fixture.OtherFile);

        // Assert
        Assert.True(result.WasDenied, result.Output);
        Assert.Equal("other", await File.ReadAllTextAsync(fixture.OtherFile, Token));
    }

    [Fact]
    public async Task Signal_ProcessOutsideTheSandbox_IsDenied()
    {
        // Arrange
        Assert.SkipUnless(HasPosixCalls, "The probe signals with the POSIX call, which this system does not have.");
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Signal, TestProcessId);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task TimeLimit_ProgramRunsLonger_IsKilled()
    {
        // Arrange
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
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
