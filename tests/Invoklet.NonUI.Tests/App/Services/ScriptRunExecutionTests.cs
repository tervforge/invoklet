using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;
using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Invoklet.Services;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class ScriptRunExecutionTests
{
    [Fact]
    public async Task ExecuteAsync_WholeScript_RunsItWithItsKindAndSecretContext()
    {
        // Arrange
        var fixture = new ScriptRunExecutionFixture();
        var sut = fixture.CreateSut();

        // Act
        var outcome = await sut.ExecuteAsync(ScriptRunExecutionFixture.Input(), _ => { }, fixture.Breakpoints,
            ScriptRunExecutionFixture.Callbacks(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(new ScriptRunOutcome(false, RunResult.Exited(0)), outcome);
        var request = Assert.Single(fixture.Created);
        Assert.Equal(MdRunKind.Program, request.Kind);
        Assert.NotNull(request.SecretContext);
        Assert.Equal(["Run();"], fixture.Scripts);
        Assert.Equal(1, fixture.BreakpointReads);
    }

    [Fact]
    public async Task ExecuteAsync_Selection_RunsAsStatements()
    {
        // Arrange
        var fixture = new ScriptRunExecutionFixture();
        var sut = fixture.CreateSut();

        // Act
        await sut.ExecuteAsync(ScriptRunExecutionFixture.Input(isSelection: true), _ => { }, fixture.Breakpoints,
            ScriptRunExecutionFixture.Callbacks(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MdRunKind.Statements, Assert.Single(fixture.Created).Kind);
    }

    [Fact]
    public async Task ExecuteAsync_HostFails_ThrowsItsError()
    {
        // Arrange
        var fixture = new ScriptRunExecutionFixture();
        fixture.Host.Setup(h => h.RunAsync(It.IsAny<string>(), It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("compile failed"));
        var sut = fixture.CreateSut();

        // Act
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.ExecuteAsync(ScriptRunExecutionFixture.Input(),
            _ => { }, fixture.Breakpoints, ScriptRunExecutionFixture.Callbacks(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal("compile failed", error.Message);
    }

    [Fact]
    public async Task ExecuteAsync_StoppedBeforeTheHost_CreatesNoHost()
    {
        // Arrange
        var fixture = new ScriptRunExecutionFixture();
        var sut = fixture.CreateSut();
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sut.ExecuteAsync(ScriptRunExecutionFixture.Input(),
            _ => { }, fixture.Breakpoints, ScriptRunExecutionFixture.Callbacks(), stopped.Token));

        // Assert
        Assert.Empty(fixture.Created);
    }

    [Theory]
    [InlineData(false, false, false, "0A0B")]
    [InlineData(true, false, false, null)]
    [InlineData(false, true, false, null)]
    [InlineData(false, false, true, null)]
    public void FingerprintOf_SavedWholeScript_IsItsDiskHashOnly(bool isSelection, bool isDirty, bool requiresConfirmation, string? expected)
    {
        // Arrange, Act
        var fingerprint = ScriptRunInput.FingerprintOf(isSelection, isDirty, requiresConfirmation, [0x0A, 0x0B]);

        // Assert
        Assert.Equal(expected, fingerprint);
    }
}
