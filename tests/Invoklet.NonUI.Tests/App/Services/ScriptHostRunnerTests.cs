using Invoklet.Contracts;
using Invoklet.Contracts.Debugging;
using Invoklet.Contracts.Models;
using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Invoklet.Services;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class ScriptHostRunnerTests
{
    [Fact]
    public async Task ExecuteAsync_Run_RunsTheScriptInTheLanguagesHostAndReportsItsOutput()
    {
        // Arrange
        var fixture = new ScriptHostRunnerFixture();
        var sut = fixture.CreateSut();

        // Act
        var result = await sut.ExecuteAsync(ScriptHostRunnerFixture.CreateRun(fixture.Request, debug: false), fixture.CreateCallbacks(),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal([fixture.Host.Object], fixture.Started);
        var (host, @event) = Assert.Single(fixture.Events);
        Assert.Same(fixture.Host.Object, host);
        Assert.Equal(new HostExecutionEvent.Output("ran", OutputKind.StandardOutput), @event);
        fixture.Host.Verify(h => h.RunAsync("Console.WriteLine(1);", It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()), Times.Once);
        fixture.Host.Verify(h => h.DisposeAsync(), Times.Once);
    }

    [Fact]
    public async Task ExecuteAsync_Debug_SetsTheBreakpointsInTheHostsSourceFileAndDebugs()
    {
        // Arrange
        var fixture = new ScriptHostRunnerFixture();
        var sut = fixture.CreateSut();
        var run = ScriptHostRunnerFixture.CreateRun(fixture.Request, debug: true, (3, "x > 1", null), (7, null, "2"));

        // Act
        var result = await sut.ExecuteAsync(run, fixture.CreateCallbacks(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        fixture.Host.Verify(h => h.AddBreakpoint(It.Is<IBreakpoint>(b =>
            b.FileName == ScriptHostRunnerFixture.SourceFilePath && b.Line == 3 && b.Condition == "x > 1" && b.HitCondition == null)), Times.Once);
        fixture.Host.Verify(h => h.AddBreakpoint(It.Is<IBreakpoint>(b =>
            b.FileName == ScriptHostRunnerFixture.SourceFilePath && b.Line == 7 && b.Condition == null && b.HitCondition == "2")), Times.Once);
        fixture.Host.Verify(h => h.RunDebugAsync("Console.WriteLine(1);", It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()), Times.Once);
        fixture.Host.Verify(h => h.RunAsync(It.IsAny<string>(), It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_DebugOnAHostWithoutADebugger_RunsTheScriptWithoutBreakpoints()
    {
        // Arrange
        var fixture = new ScriptHostRunnerFixture(supportsDebug: false);
        var sut = fixture.CreateSut();
        var run = ScriptHostRunnerFixture.CreateRun(fixture.Request, debug: true, (3, null, null));

        // Act
        var result = await sut.ExecuteAsync(run, fixture.CreateCallbacks(), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        fixture.Host.Verify(h => h.RunAsync("Console.WriteLine(1);", It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()), Times.Once);
        fixture.Host.Verify(h => h.AddBreakpoint(It.IsAny<IBreakpoint>()), Times.Never);
        fixture.Host.Verify(h => h.RunDebugAsync(It.IsAny<string>(), It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExecuteAsync_BreakpointHitWhileDebugging_IsReportedWithItsHost()
    {
        // Arrange
        var fixture = new ScriptHostRunnerFixture();
        var context = fixture.RaiseBreakpointHitWhileDebugging();
        var sut = fixture.CreateSut();

        // Act
        await sut.ExecuteAsync(ScriptHostRunnerFixture.CreateRun(fixture.Request, debug: true), fixture.CreateCallbacks(),
            TestContext.Current.CancellationToken);

        // Assert
        var (host, hit) = Assert.Single(fixture.Hits);
        Assert.Same(fixture.Host.Object, host);
        Assert.Same(context, hit);
    }

    [Fact]
    public async Task ExecuteAsync_HostFails_ReturnsTheErrorAndDisposesTheHost()
    {
        // Arrange
        var fixture = new ScriptHostRunnerFixture();
        var error = fixture.SetupRunFailure();
        var sut = fixture.CreateSut();

        // Act
        var result = await sut.ExecuteAsync(ScriptHostRunnerFixture.CreateRun(fixture.Request, debug: false), fixture.CreateCallbacks(),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(error, result.Error);
        fixture.Host.Verify(h => h.DisposeAsync(), Times.Once);
    }
}
