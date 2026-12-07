using Invoklet.Contracts.Models;
using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Invoklet.Services;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class RunEventRouterTests
{
    [Fact]
    public void Handle_OutputOfTheCurrentRun_IsShownOnTheUiThread()
    {
        // Arrange
        var fixture = new RunEventRouterFixture();
        var sut = fixture.CreateSut(out _);

        // Act
        sut.Handle(fixture.Host, RunEventRouterFixture.Output("hello"));
        var shownBeforeTheUiRan = fixture.View.Invocations.Count;
        fixture.RunPosted();

        // Assert
        Assert.Equal(0, shownBeforeTheUiRan);
        fixture.View.Verify(v => v.AppendOutput("hello", OutputKind.StandardOutput), Times.Once);
    }

    [Fact]
    public void Handle_OutputPostedBeforeAStop_IsDropped()
    {
        // Arrange
        var fixture = new RunEventRouterFixture();
        var sut = fixture.CreateSut(out _);
        sut.Handle(fixture.Host, RunEventRouterFixture.Output("late"));

        // Act
        fixture.Run.Stop();
        fixture.RunPosted();

        // Assert
        fixture.View.Verify(v => v.AppendOutput(It.IsAny<string>(), It.IsAny<OutputKind>()), Times.Never);
    }

    [Fact]
    public void Handle_EventOfAHostNoLongerRunning_IsDropped()
    {
        // Arrange
        var fixture = new RunEventRouterFixture();
        var sut = fixture.CreateSut(out _);
        fixture.RunningHost = null;

        // Act
        sut.Handle(fixture.Host, new HostExecutionEvent.InputRequested("Name?", false));
        fixture.RunPosted();

        // Assert
        Assert.Empty(fixture.View.Invocations);
    }

    [Fact]
    public void Handle_Stage_IsRecordedAtOnceAndShownLater()
    {
        // Arrange
        var fixture = new RunEventRouterFixture();
        var sut = fixture.CreateSut(out _);

        // Act
        sut.Handle(fixture.Host, new HostExecutionEvent.Stage(RunStage.ReadingConnectionSchemas, "db"));
        var reachedBeforeTheUiRan = fixture.Run.StageReached;
        fixture.RunPosted();

        // Assert
        Assert.Equal(RunStage.ReadingConnectionSchemas, reachedBeforeTheUiRan);
        fixture.View.Verify(v => v.ShowStage(RunStage.ReadingConnectionSchemas, "db"), Times.Once);
    }

    [Fact]
    public void Handle_Compiled_ShowsTheIlOnTheHostThreadAndRefreshesPackagesLater()
    {
        // Arrange
        var fixture = new RunEventRouterFixture();
        var sut = fixture.CreateSut(out var generation);

        // Act
        sut.Handle(fixture.Host, new HostExecutionEvent.Compiled("out.dll"));
        var refreshedBeforeTheUiRan = fixture.View.Invocations.Any(i => i.Method.Name == nameof(IRunEventView.RefreshPackages));
        fixture.RunPosted();

        // Assert
        fixture.View.Verify(v => v.ShowIl("out.dll", generation), Times.Once);
        Assert.False(refreshedBeforeTheUiRan);
        fixture.View.Verify(v => v.RefreshPackages(), Times.Once);
    }

    [Fact]
    public void Post_TabClosed_RunsNothing()
    {
        // Arrange
        var fixture = new RunEventRouterFixture();
        var sut = fixture.CreateSut(out _);
        var ran = false;
        sut.Post(() => ran = true);

        // Act
        fixture.View.Setup(v => v.IsClosed).Returns(true);
        fixture.RunPosted();

        // Assert
        Assert.False(ran);
    }
}
