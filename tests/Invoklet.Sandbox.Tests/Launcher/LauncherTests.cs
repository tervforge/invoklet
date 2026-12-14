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
