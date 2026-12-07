using Invoklet.Contracts;
using Invoklet.Contracts.Models;
using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Invoklet.Services;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class ScriptRunSessionTests
{
    [Fact]
    public async Task RunAsync_HostExits_ShowsQueuedOutputBeforeTheEndAndThenSaves()
    {
        // Arrange
        var fixture = new ScriptRunSessionFixture();
        var sut = fixture.CreateSut();

        // Act
        await sut.RunAsync(ScriptRunSessionFixture.Start, ScriptRunSessionFixture.Exits(3));

        // Assert
        Assert.Equal(["check", "starting", "flush", "tooltip", "finished", "save"], fixture.View.Calls);
        Assert.Equal((false, RunResult.Exited(3)), fixture.View.Finished);
        Assert.Null(fixture.View.RunCts);
        Assert.False(fixture.Run.InProgress);
    }

    [Fact]
    public async Task RunAsync_StoppedDuringTheChecks_StartsNothing()
    {
        // Arrange
        var fixture = new ScriptRunSessionFixture();
        fixture.View.DuringCheck = fixture.Run.Stop;
        var executed = false;
        var sut = fixture.CreateSut();

        // Act
        await sut.RunAsync(ScriptRunSessionFixture.Start, attempt =>
        {
            executed = true;
            return ScriptRunSessionFixture.Exits(0)(attempt);
        });

        // Assert
        Assert.False(executed);
        Assert.Equal(["check", "blocked"], fixture.View.Calls);
    }

    [Fact]
    public async Task RunAsync_StoppedWhileShownAsStarting_CreatesNoCancellationAndShowsCancelled()
    {
        // Arrange
        var fixture = new ScriptRunSessionFixture();
        fixture.View.DuringStarting = fixture.Run.Stop;
        var sut = fixture.CreateSut();

        // Act
        await sut.RunAsync(ScriptRunSessionFixture.Start, ScriptRunSessionFixture.Exits(0));

        // Assert
        Assert.Equal(["check", "starting", "cancelled before start"], fixture.View.Calls);
        Assert.Null(fixture.View.RunCts);
        Assert.False(fixture.Run.InProgress);
    }

    [Fact]
    public async Task RunAsync_Cancelled_EndsAsCancelled()
    {
        // Arrange
        var fixture = new ScriptRunSessionFixture();
        var sut = fixture.CreateSut();

        // Act
        await sut.RunAsync(ScriptRunSessionFixture.Start, _ => throw new OperationCanceledException());

        // Assert
        Assert.Equal((true, null), fixture.View.Finished);
    }

    [Fact]
    public async Task RunAsync_HostFails_ShowsTheFailureWithItsStageBeforeTheEnd()
    {
        // Arrange
        var fixture = new ScriptRunSessionFixture();
        var sut = fixture.CreateSut();

        // Act
        await sut.RunAsync(ScriptRunSessionFixture.Start, attempt =>
        {
            fixture.Run.ReachStage(attempt.Generation, RunStage.ReadingConnectionSchemas);
            throw new InvalidOperationException("boom");
        });

        // Assert
        Assert.Equal(["check", "starting", "failure boom ReadingConnectionSchemas", "flush", "tooltip", "finished", "save"],
            fixture.View.Calls);
    }

    [Fact]
    public async Task RunAsync_HostStarted_IsTheRunningHostUntilTheEnd()
    {
        // Arrange
        var fixture = new ScriptRunSessionFixture();
        var host = new Mock<ILanguageHost>().Object;
        ILanguageHost? whileRunning = null;
        var sut = fixture.CreateSut();

        // Act
        await sut.RunAsync(ScriptRunSessionFixture.Start, attempt =>
        {
            attempt.Started(host);
            whileRunning = fixture.View.RunningHost;
            return ScriptRunSessionFixture.Exits(0)(attempt);
        });

        // Assert
        Assert.Same(host, whileRunning);
        Assert.Null(fixture.View.RunningHost);
    }

    [Fact]
    public async Task RunAsync_AnotherRunTookTheTab_LeavesItsEndAlone()
    {
        // Arrange
        var fixture = new ScriptRunSessionFixture();
        using var next = new CancellationTokenSource();
        var sut = fixture.CreateSut();

        // Act
        await sut.RunAsync(ScriptRunSessionFixture.Start, attempt =>
        {
            fixture.View.RunCts = next;
            return ScriptRunSessionFixture.Exits(0)(attempt);
        });

        // Assert
        Assert.DoesNotContain("finished", fixture.View.Calls);
        Assert.Same(next, fixture.View.RunCts);
        Assert.False(fixture.Run.InProgress);
    }
}
