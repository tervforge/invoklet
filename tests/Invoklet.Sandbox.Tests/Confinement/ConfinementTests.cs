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

    /// <summary>Whether the sandbox kills what the program leaves running as soon as the program exits, as the Linux and
    /// macOS launcher does; elsewhere that waits for dispose.</summary>
    protected virtual bool StopsTheRunWhenTheProgramExits => false;

    /// <summary>Waits up to ten seconds for <paramref name="id"/> to be gone.</summary>
    private static async Task<bool> IsGoneSoonAsync(int id)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (IsRunning(id) && DateTime.UtcNow < deadline)
            await Task.Delay(100, Token);
        return !IsRunning(id);
    }

    /// <summary>Whether <paramref name="id"/> is a live process; a zombie waiting for its new parent counts as gone.</summary>
    private static bool IsRunning(int id)
    {
        if (OperatingSystem.IsLinux())
        {
            try
            {
                var stat = File.ReadAllText($"/proc/{id}/stat");
                return stat[(stat.LastIndexOf(')') + 2)..][0] != 'Z';
            }
            catch (IOException)
            {
                return false;
            }
        }
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>The file's Unix mode; none on Windows, where the tests that read it skip.</summary>
    private static UnixFileMode ModeOf(string path) =>
        OperatingSystem.IsWindows() ? UnixFileMode.None : File.GetUnixFileMode(path);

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
    public async Task ChangeMode_ReadOnlyFile_IsDenied()
    {
        // Arrange
        Assert.SkipUnless(HasPosixCalls, "Unix file modes do not exist on this system.");
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowRead(fixture.Other).Build();
        var before = ModeOf(fixture.OtherFile);

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.ChangeMode, fixture.OtherFile);

        // Assert
        Assert.True(result.WasDenied, result.Output);
        Assert.Equal(before, ModeOf(fixture.OtherFile));
    }

    [Fact]
    public async Task Touch_ReadOnlyFile_IsDenied()
    {
        // Arrange
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowRead(fixture.Other).Build();
        var before = File.GetLastWriteTimeUtc(fixture.OtherFile);

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Touch, fixture.OtherFile);

        // Assert
        Assert.True(result.WasDenied, result.Output);
        Assert.Equal(before, File.GetLastWriteTimeUtc(fixture.OtherFile));
    }

    [Fact]
    public async Task Copy_IntoTheWritableFolder_Works()
    {
        // Arrange
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowWrite(fixture.Granted).Build();
        var copy = Path.Combine(fixture.Granted, "copy.txt");

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token,
            ProbeProtocol.Copy, fixture.GrantedFile, copy);

        // Assert
        Assert.True(result.Worked, result.Output);
        Assert.Equal("granted", await File.ReadAllTextAsync(copy, Token));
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
    public async Task Dispose_ProgramExitedBeforeItsChild_KillsTheChild()
    {
        // Arrange
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowAnyProcess().Build();
        var startInfo = ProbeRunner.StartInfo(fixture.Granted, ProbeProtocol.Orphan);
        int child;

        // Act
        await using (var process = sut.Start(startInfo, policy))
        {
            process.StandardInput.Close();
            var output = await process.StandardOutput.ReadToEndAsync(Token);
            await process.WaitForExitAsync(Token);
            Assert.Equal(0, process.ExitCode);
            child = int.Parse(output.Split('\n')[0].Trim(), System.Globalization.CultureInfo.InvariantCulture);
        }

        // Assert
        Assert.True(await IsGoneSoonAsync(child), $"The child {child} still runs after the sandboxed process was disposed.");
    }

    [Fact]
    public async Task Exit_ProgramLeavesAChildRunning_KillsTheChildBeforeDispose()
    {
        // Arrange
        Assert.SkipUnless(StopsTheRunWhenTheProgramExits, "This sandbox stops what the program leaves running on dispose.");
        using var fixture = new ConfinementFixture();
        var sut = CreateSandbox();
        var policy = ProbeRunner.MinimalPolicy().AllowAnyProcess().Build();
        var startInfo = ProbeRunner.StartInfo(fixture.Granted, ProbeProtocol.Orphan);
        await using var process = sut.Start(startInfo, policy);
        process.StandardInput.Close();

        // Act
        var output = await process.StandardOutput.ReadToEndAsync(Token);
        await process.WaitForExitAsync(Token);

        // Assert
        Assert.Equal(0, process.ExitCode);
        var child = int.Parse(output.Split('\n')[0].Trim(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(await IsGoneSoonAsync(child), $"The child {child} still runs after the program exited.");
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
