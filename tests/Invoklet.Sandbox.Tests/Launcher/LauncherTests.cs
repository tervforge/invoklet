using Invoklet.Sandbox.Launching;
using Xunit;

namespace Invoklet.Sandbox.Tests.Launcher;

/// <summary>The launcher's own checks, run against the published binary on Linux and macOS.</summary>
[Trait("Category", "Integration")]
public sealed class LauncherTests
{
    public LauncherTests()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsMacOS(), "The launcher runs on Linux and macOS only.");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PolicyFile_IsDeletedBeforeTheProgramRuns()
    {
        // Arrange
        using var fixture = new LauncherFixture();
        var program = LauncherFixture.TrueProgram;
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(program));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, policyFile, program);

        // Assert
        Assert.True(exitCode == 0, errors);
        Assert.False(File.Exists(policyFile));
    }

    [Fact]
    public async Task CorruptPolicy_RefusesToStartAndDeletesIt()
    {
        // Arrange
        using var fixture = new LauncherFixture();
        var policyFile = fixture.WritePolicy("{ not json");

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, policyFile, LauncherFixture.TrueProgram);

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.StartsWith(LauncherProtocol.MessagePrefix, errors, StringComparison.Ordinal);
        Assert.False(File.Exists(policyFile));
    }

    [Fact]
    public async Task UnknownField_RefusesToStart()
    {
        // Arrange
        using var fixture = new LauncherFixture();
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(LauncherFixture.TrueProgram)
            .Replace("{", "{\"sandbox\":false,", StringComparison.Ordinal));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, policyFile, LauncherFixture.TrueProgram);

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("sandbox", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OtherFormatVersion_RefusesToStart()
    {
        // Arrange
        using var fixture = new LauncherFixture();
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(LauncherFixture.TrueProgram)
            .Replace($"\"v\":{LauncherPolicy.CurrentVersion}", $"\"v\":{LauncherPolicy.CurrentVersion + 1}",
                StringComparison.Ordinal));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, policyFile, LauncherFixture.TrueProgram);

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains($"version {LauncherPolicy.CurrentVersion + 1}", errors, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("NOVALUE")]
    [InlineData("=value")]
    public async Task EnvironmentEntryWithoutName_RefusesToStart(string entry)
    {
        // Arrange
        using var fixture = new LauncherFixture();
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(LauncherFixture.TrueProgram)
            .Replace("\"environment\":[]", $"\"environment\":[\"{entry}\"]", StringComparison.Ordinal));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, policyFile, LauncherFixture.TrueProgram);

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains(entry, errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingPolicyFile_RefusesToStart()
    {
        // Arrange
        using var fixture = new LauncherFixture();

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(
            Token, Path.Combine(fixture.Root, "missing.json"), LauncherFixture.TrueProgram);

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("missing.json", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RelativePaths_IsAUsageError()
    {
        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, "policy.json", "true");

        // Assert
        Assert.Equal(LauncherProtocol.UsageExitCode, exitCode);
        Assert.Contains("usage", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InheritedFileDescriptor_IsClosedBeforeTheProgramRuns()
    {
        // Arrange
        // The shell opens a file the policy does not grant on descriptor 3 and then becomes the launcher, as a host that
        // leaks a descriptor would. Reading through it would get past every file rule.
        using var fixture = new LauncherFixture();
        var secret = Path.Combine(fixture.Root, "secret.txt");
        await File.WriteAllTextAsync(secret, "inherited secret\n", Token);
        const string shell = "/bin/sh";
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(shell));
        var startInfo = new System.Diagnostics.ProcessStartInfo(shell)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[]
                 {
                     "-c", "exec 3<\"$1\"; exec \"$2\" \"$3\" /bin/sh -c 'read line <&3; echo \"read: $line\"'", "sh",
                     secret, LauncherFixture.LauncherPath, policyFile,
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        // Act
        using var process = System.Diagnostics.Process.Start(startInfo)!;
        var errors = process.StandardError.ReadToEndAsync(Token);
        var output = await process.StandardOutput.ReadToEndAsync(Token);
        await process.WaitForExitAsync(Token);

        // Assert
        Assert.Contains("read:", output, StringComparison.Ordinal);
        Assert.DoesNotContain("inherited secret", output, StringComparison.Ordinal);
        _ = await errors;
    }

    [Fact]
    public async Task ExitCode_IsTheProgramsOwn()
    {
        // Arrange
        using var fixture = new LauncherFixture();
        const string shell = "/bin/sh";
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(shell));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, policyFile, shell, "-c", "exit 42");

        // Assert
        Assert.True(exitCode == 42, errors);
    }

    [Fact]
    public async Task SignalledProgram_ExitsWith128PlusTheSignal()
    {
        // Arrange
        using var fixture = new LauncherFixture();
        const string shell = "/bin/sh";
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(shell));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, policyFile, shell, "-c", "kill -9 $$");

        // Assert
        Assert.True(exitCode == 128 + 9, errors);
    }

    [Fact]
    public async Task Program_GetsSigpipeAtItsDefault()
    {
        // Arrange
        // The launcher's own runtime ignores SIGPIPE; the program must get it back at its default.
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The program reads its signal dispositions from /proc, which Linux has.");
        using var fixture = new LauncherFixture();
        const string shell = "/bin/sh";
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(shell));

        // Act
        var (exitCode, output, errors) = await LauncherFixture.RunLauncherWithOutputAsync(Token, policyFile, shell, "-c",
            "while read -r name value; do if [ \"$name\" = SigIgn: ]; then echo \"$value\"; fi; done </proc/self/status");

        // Assert
        Assert.True(exitCode == 0, errors);
        var ignored = Convert.ToUInt64(output.Trim(), 16);
        Assert.Equal(0UL, ignored & (1UL << (13 - 1)));
    }

    [Fact]
    public async Task ProgramClosesItsOutput_ReaderSeesEndOfFileWhileItRuns()
    {
        // Arrange
        // The program closes stdout and stderr, then waits for input; nothing else may keep the pipes open.
        using var fixture = new LauncherFixture();
        const string shell = "/bin/sh";
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(shell));
        var startInfo = new System.Diagnostics.ProcessStartInfo(LauncherFixture.LauncherPath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[] { policyFile, shell, "-c", "exec 1>&- 2>&-; read -r line" })
            startInfo.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(startInfo)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        // Act
        var output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = await process.StandardError.ReadToEndAsync(timeout.Token);
        var runningAfterEndOfFile = !process.HasExited;
        await process.StandardInput.WriteLineAsync("done");
        process.StandardInput.Close();
        await process.WaitForExitAsync(Token);

        // Assert
        Assert.Equal("", output);
        Assert.True(runningAfterEndOfFile, errors);
        Assert.True(process.ExitCode == 0, errors);
    }

    [Fact]
    public async Task ProgramMissing_ExitsWithExecFailed()
    {
        // Arrange
        using var fixture = new LauncherFixture();
        var missing = Path.Combine(fixture.Root, "no-such-program");
        var policyFile = fixture.WritePolicy(LauncherFixture.PolicyFor(missing));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, policyFile, missing);

        // Assert
        Assert.Equal(LauncherProtocol.ExecFailedExitCode, exitCode);
        Assert.Contains("no-such-program", errors, StringComparison.Ordinal);
    }
}
