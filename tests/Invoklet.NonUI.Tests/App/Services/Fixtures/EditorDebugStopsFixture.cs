using Invoklet.Contracts.Debugging;
using Invoklet.Contracts.Models;
using Invoklet.Services;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class EditorDebugStopsFixture
{
    public Mock<IEditorDebugStopView> View { get; } = new();

    public EditorDebugStopsFixture()
    {
        View.SetupProperty(view => view.CurrentStop);
        View.SetupProperty(view => view.RunState);
    }

    public EditorDebugStops CreateSut() => new(View.Object);

    /// <summary>A stop at <paramref name="breakpointLine"/>, whose top frame is at <paramref name="frameLine"/> when given.</summary>
    public static Mock<IBreakpointHitContext> Stop(int breakpointLine = 3, int? frameLine = null,
        DebugStopReason reason = DebugStopReason.Breakpoint, DebugExceptionInfo? exception = null)
    {
        var breakpoint = new Mock<IBreakpoint>();
        breakpoint.SetupGet(item => item.Line).Returns(breakpointLine);
        var frames = new List<IStackFrame>();
        if (frameLine is { } line)
        {
            var frame = new Mock<IStackFrame>();
            frame.SetupGet(item => item.Line).Returns(line);
            frames.Add(frame.Object);
        }

        var stop = new Mock<IBreakpointHitContext>();
        stop.SetupGet(item => item.Breakpoint).Returns(breakpoint.Object);
        stop.SetupGet(item => item.CallStack).Returns(frames);
        stop.SetupGet(item => item.StopReason).Returns(reason);
        stop.SetupGet(item => item.Exception).Returns(exception);
        return stop;
    }

    public static DebugExceptionInfo Exception(bool unhandled) =>
        new("System.InvalidOperationException", "Broken.", null, null, unhandled);
}
