using Invoklet.Contracts;
using Invoklet.Contracts.Models;
using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Invoklet.UserControls.Models;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class EditorDebugStopsTests
{
    [Fact]
    public void Enter_ABreakpointWithAFrame_ShowsTheFrameLineAndPauses()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var stop = EditorDebugStopsFixture.Stop(breakpointLine: 3, frameLine: 7);
        var sut = fixture.CreateSut();

        // Act
        sut.Enter(stop.Object);

        // Assert
        Assert.Same(stop.Object, fixture.View.Object.CurrentStop);
        Assert.Equal(RunState.Paused, fixture.View.Object.RunState);
        fixture.View.Verify(view => view.ShowStop(stop.Object, 7), Times.Once);
        fixture.View.Verify(view => view.ShowStatus("Paused", "Invoklet.Status.PausedBrush"), Times.Once);
    }

    [Fact]
    public void Enter_NoCallStack_ShowsTheBreakpointLine()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var stop = EditorDebugStopsFixture.Stop(breakpointLine: 3);
        var sut = fixture.CreateSut();

        // Act
        sut.Enter(stop.Object);

        // Assert
        fixture.View.Verify(view => view.ShowStop(stop.Object, 3), Times.Once);
    }

    [Fact]
    public void Enter_AnyStop_DropsTheOldWatchValuesAndHoverBeforeEvaluatingAgain()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var calls = new List<string>();
        fixture.View.Setup(view => view.CancelWatchEvaluations()).Callback(() => calls.Add("cancel"));
        fixture.View.Setup(view => view.InvalidateHoverTooltip()).Callback(() => calls.Add("hover"));
        fixture.View.Setup(view => view.EvaluateWatches()).Callback(() => calls.Add("evaluate"));
        var sut = fixture.CreateSut();

        // Act
        sut.Enter(EditorDebugStopsFixture.Stop().Object);

        // Assert
        Assert.Equal(["cancel", "hover", "evaluate"], calls);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Enter_AnExceptionStop_ShowsTheTypeAndKeepsOnlyAnUnhandledOne(bool unhandled, int kept)
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var exception = EditorDebugStopsFixture.Exception(unhandled);
        var sut = fixture.CreateSut();

        // Act
        sut.Enter(EditorDebugStopsFixture.Stop(reason: DebugStopReason.Exception, exception: exception).Object);

        // Assert
        fixture.View.Verify(view => view.KeepUnhandled(exception), Times.Exactly(kept));
        fixture.View.Verify(view => view.ShowStatus($"Paused on {DebugPanelViewModel.ShortTypeName(exception)}",
            "Invoklet.Status.ErrorBrush"), Times.Once);
    }

    [Fact]
    public void Resume_FromAStop_LeavesItAndResumesWithTheAction()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var stop = EditorDebugStopsFixture.Stop();
        var sut = fixture.CreateSut();
        sut.Enter(stop.Object);

        // Act
        sut.Resume(DebugAction.StepOver);

        // Assert
        stop.Verify(item => item.Resume(DebugAction.StepOver), Times.Once);
        Assert.Null(fixture.View.Object.CurrentStop);
        Assert.Equal(RunState.RunDebug, fixture.View.Object.RunState);
        fixture.View.Verify(view => view.ClearStop(), Times.Once);
        fixture.View.Verify(view => view.ShowStatus("Process", "Invoklet.Status.RunningBrush"), Times.Once);
    }

    [Fact]
    public async Task RunToCursorAsync_FromAStop_RunsToTheCaretLine()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var stop = EditorDebugStopsFixture.Stop();
        fixture.View.SetupGet(view => view.CaretLine).Returns(12);
        var sut = fixture.CreateSut();
        sut.Enter(stop.Object);

        // Act
        await sut.RunToCursorAsync();

        // Assert
        stop.Verify(item => item.RunToCursorAsync(12, default), Times.Once);
        Assert.Null(fixture.View.Object.CurrentStop);
    }

    [Fact]
    public async Task RunToCursorAsync_NotStopped_DoesNothing()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var sut = fixture.CreateSut();

        // Act
        await sut.RunToCursorAsync();

        // Assert
        fixture.View.Verify(view => view.ClearStop(), Times.Never);
    }

    [Fact]
    public async Task RunToCursorAsync_TheDebuggerFails_ShowsTheError()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var stop = EditorDebugStopsFixture.Stop();
        var error = new InvalidOperationException("No debugger.");
        stop.Setup(item => item.RunToCursorAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);
        var sut = fixture.CreateSut();
        sut.Enter(stop.Object);

        // Act
        await sut.RunToCursorAsync();

        // Assert
        fixture.View.Verify(view => view.ShowError(error), Times.Once);
    }

    [Fact]
    public async Task PauseAsync_ADebugRun_PausesTheHostWithTheRunsToken()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var host = new Mock<ILanguageHost>();
        using var run = new CancellationTokenSource();
        fixture.View.Object.RunState = RunState.RunDebug;
        fixture.View.SetupGet(view => view.RunningHost).Returns(host.Object);
        fixture.View.SetupGet(view => view.RunToken).Returns(run.Token);
        var sut = fixture.CreateSut();

        // Act
        await sut.PauseAsync();

        // Assert
        host.Verify(item => item.PauseAsync(run.Token), Times.Once);
    }

    [Fact]
    public async Task PauseAsync_NotADebugRun_LeavesTheHostAlone()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var host = new Mock<ILanguageHost>();
        fixture.View.Object.RunState = RunState.Run;
        fixture.View.SetupGet(view => view.RunningHost).Returns(host.Object);
        var sut = fixture.CreateSut();

        // Act
        await sut.PauseAsync();

        // Assert
        host.Verify(item => item.PauseAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PauseAsync_TheRunEndsMeanwhile_ShowsNoError()
    {
        // Arrange
        var fixture = new EditorDebugStopsFixture();
        var host = new Mock<ILanguageHost>();
        host.Setup(item => item.PauseAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException());
        fixture.View.Object.RunState = RunState.RunDebug;
        fixture.View.SetupGet(view => view.RunningHost).Returns(host.Object);
        var sut = fixture.CreateSut();

        // Act
        await sut.PauseAsync();

        // Assert
        fixture.View.Verify(view => view.ShowError(It.IsAny<Exception>()), Times.Never);
    }
}
