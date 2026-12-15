using System.Diagnostics;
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

    private const string Shell = "/bin/sh";

    private static byte[] ShellPolicy => LauncherFixture.Message(LauncherFixture.PolicyFor(Shell));

    [Fact]
    public async Task Policy_LeavesTheRestOfStandardInputToTheProgram()
    {
        // Arrange
        byte[] input = [.. ShellPolicy, .. "hello\n"u8];

        // Act
        var (exitCode, output, errors) = await LauncherFixture.RunLauncherWithOutputAsync(Token, input,
            LauncherFixture.Arguments(Shell, "-c", "read -r line; echo \"got: $line\""));

        // Assert
        Assert.True(exitCode == 0, errors);
        Assert.Equal("got: hello", output.Trim());
    }

    [Fact]
    public async Task Program_HasNoCapabilities()
    {
        // Arrange
        // Run as root the program would otherwise keep every capability, and get them back on each execve.
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Capabilities are a Linux matter.");
        const string script = "while read -r line; do case $line in Cap*) echo \"$line\";; esac; done </proc/self/status";

        // Act
        var (exitCode, output, errors) = await LauncherFixture.RunLauncherWithOutputAsync(Token, ShellPolicy,
            LauncherFixture.Arguments(Shell, "-c", script));

        // Assert
        Assert.True(exitCode == 0, errors);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(5, lines.Length);
        Assert.All(lines, line => Assert.EndsWith("0000000000000000", line.Trim(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task CorruptPolicy_RefusesToStart()
    {
        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, LauncherFixture.Message("{ not json"),
            LauncherFixture.Arguments(LauncherFixture.TrueProgram));

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.StartsWith(LauncherProtocol.MessagePrefix, errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoPolicyOnStandardInput_RefusesToStart()
    {
        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, [],
            LauncherFixture.Arguments(LauncherFixture.TrueProgram));

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("did not arrive", errors, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("99999999999\n{}")]
    [InlineData("0\n")]
    public async Task PolicyWithoutAValidLength_RefusesToStart(string input)
    {
        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, System.Text.Encoding.ASCII.GetBytes(input),
            LauncherFixture.Arguments(LauncherFixture.TrueProgram));

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.StartsWith(LauncherProtocol.MessagePrefix, errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PolicyShorterThanItsLength_RefusesToStart()
    {
        // Arrange
        var policy = LauncherFixture.PolicyFor(LauncherFixture.TrueProgram);
        var input = System.Text.Encoding.UTF8.GetBytes($"{policy.Length + 10}\n{policy}");

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, input,
            LauncherFixture.Arguments(LauncherFixture.TrueProgram));

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("ended early", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownField_RefusesToStart()
    {
        // Arrange
        var input = LauncherFixture.Message(LauncherFixture.PolicyFor(LauncherFixture.TrueProgram)
            .Replace("{", "{\"sandbox\":false,", StringComparison.Ordinal));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, input,
            LauncherFixture.Arguments(LauncherFixture.TrueProgram));

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("sandbox", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OtherFormatVersion_RefusesToStart()
    {
        // Arrange
        var input = LauncherFixture.Message(LauncherFixture.PolicyFor(LauncherFixture.TrueProgram)
            .Replace($"\"v\":{LauncherPolicy.CurrentVersion}", $"\"v\":{LauncherPolicy.CurrentVersion + 1}",
                StringComparison.Ordinal));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, input,
            LauncherFixture.Arguments(LauncherFixture.TrueProgram));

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
        var input = LauncherFixture.Message(LauncherFixture.PolicyFor(LauncherFixture.TrueProgram)
            .Replace("\"environment\":[]", $"\"environment\":[\"{entry}\"]", StringComparison.Ordinal));

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, input,
            LauncherFixture.Arguments(LauncherFixture.TrueProgram));

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains(entry, errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RelativeProgram_IsAUsageError()
    {
        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, [], LauncherFixture.Arguments("true"));

        // Assert
        Assert.Equal(LauncherProtocol.UsageExitCode, exitCode);
        Assert.Contains("usage", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoHost_IsAUsageError()
    {
        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, ShellPolicy, Shell, "-c", "true");

        // Assert
        Assert.Equal(LauncherProtocol.UsageExitCode, exitCode);
        Assert.Contains("usage", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HostIsNotTheParent_RefusesToStart()
    {
        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, ShellPolicy,
            "--host", "1", Shell, "-c", "true");

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("already gone", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HostDies_TheProgramIsKilled()
    {
        // Arrange
        // A shell is the host: it starts the launcher in the background with its own pid and exits. The program prints
        // its pid and then spins; the launcher must notice that its host has gone and kill it.
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The check reads /proc, which Linux has.");
        using var fixture = new LauncherFixture();
        var input = Path.Combine(fixture.Root, "input");
        var output = Path.Combine(fixture.Root, "output");
        await File.WriteAllBytesAsync(input, ShellPolicy, Token);
        var startInfo = new ProcessStartInfo(Shell) { RedirectStandardError = true };
        foreach (var argument in new[]
                 {
                     "-c", "\"$1\" --host $$ /bin/sh -c 'echo $$; while :; do :; done' <\"$2\" >\"$3\" 2>/dev/null & sleep 1",
                     "sh", LauncherFixture.LauncherPath, input, output,
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        // Act
        using (var host = Process.Start(startInfo)!)
            await host.WaitForExitAsync(Token);
        var pid = (await File.ReadAllTextAsync(output, Token)).Trim();
        var gone = false;
        for (var i = 0; i < 50 && !gone; i++)
        {
            gone = !Directory.Exists($"/proc/{pid}");
            if (!gone)
                await Task.Delay(100, Token);
        }

        // Assert
        Assert.NotEqual("", pid);
        Assert.True(gone, $"The program {pid} still runs after its host exited.");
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
        var input = Path.Combine(fixture.Root, "input");
        await File.WriteAllBytesAsync(input, ShellPolicy, Token);
        var startInfo = new ProcessStartInfo(Shell)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[]
                 {
                     "-c", "exec 3<\"$1\"; exec \"$2\" --host \"$4\" /bin/sh -c 'read line <&3; echo \"read: $line\"' <\"$3\"",
                     "sh", secret, LauncherFixture.LauncherPath, input,
                     Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        // Act
        using var process = Process.Start(startInfo)!;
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
        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, ShellPolicy,
            LauncherFixture.Arguments(Shell, "-c", "exit 42"));

        // Assert
        Assert.True(exitCode == 42, errors);
    }

    [Fact]
    public async Task SignalledProgram_ExitsWith128PlusTheSignal()
    {
        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token, ShellPolicy,
            LauncherFixture.Arguments(Shell, "-c", "kill -9 $$"));

        // Assert
        Assert.True(exitCode == 128 + 9, errors);
    }

    [Fact]
    public async Task Program_GetsSigpipeAtItsDefault()
    {
        // Arrange
        // The launcher's own runtime ignores SIGPIPE; the program must get it back at its default.
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The program reads its signal dispositions from /proc, which Linux has.");

        // Act
        var (exitCode, output, errors) = await LauncherFixture.RunLauncherWithOutputAsync(Token, ShellPolicy,
            LauncherFixture.Arguments(Shell, "-c",
                "while read -r name value; do if [ \"$name\" = SigIgn: ]; then echo \"$value\"; fi; done </proc/self/status"));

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
        var startInfo = new ProcessStartInfo(LauncherFixture.LauncherPath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in LauncherFixture.Arguments(Shell, "-c", "exec 1>&- 2>&-; read -r line"))
            startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo)!;
        await process.StandardInput.BaseStream.WriteAsync(ShellPolicy, Token);
        await process.StandardInput.BaseStream.FlushAsync(Token);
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
    public async Task GrantedPathWithASymbolicLink_RefusesToStart()
    {
        // Arrange
        // The host resolves links when the run starts; a link that is there when the launcher confines means the path
        // was swapped, and Landlock would grant where it points.
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Landlock opens the granted paths on Linux only.");
        using var fixture = new LauncherFixture();
        var target = Directory.CreateDirectory(Path.Combine(fixture.Root, "target")).FullName;
        var link = Path.Combine(fixture.Root, "link");
        File.CreateSymbolicLink(link, target);
        var parsed = System.Text.Json.JsonSerializer.Deserialize(LauncherFixture.PolicyFor(LauncherFixture.TrueProgram),
            LauncherPolicyJson.Default.LauncherPolicy)!;
        parsed.Read = [.. parsed.Read, link];
        var policy = System.Text.Json.JsonSerializer.Serialize(parsed, LauncherPolicyJson.Default.LauncherPolicy);

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token,
            LauncherFixture.Message(policy), LauncherFixture.Arguments(LauncherFixture.TrueProgram));

        // Assert
        Assert.Equal(LauncherProtocol.SetupFailedExitCode, exitCode);
        Assert.Contains("symbolic link", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProgramMissing_ExitsWithExecFailed()
    {
        // Arrange
        using var fixture = new LauncherFixture();
        var missing = Path.Combine(fixture.Root, "no-such-program");

        // Act
        var (exitCode, errors) = await LauncherFixture.RunLauncherAsync(Token,
            LauncherFixture.Message(LauncherFixture.PolicyFor(missing)), LauncherFixture.Arguments(missing));

        // Assert
        Assert.Equal(LauncherProtocol.ExecFailedExitCode, exitCode);
        Assert.Contains("no-such-program", errors, StringComparison.Ordinal);
    }
}
