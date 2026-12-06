using Invoklet.Contracts;
using Invoklet.Contracts.Debugging;
using Invoklet.Contracts.Models;
using Invoklet.Services;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

// The registry hands out the mocked host; the callbacks record what the runner reports, so a test can say which host
// reported what.
internal sealed class ScriptHostRunnerFixture
{
    public const string Language = "csharp";

    public const string SourceFilePath = "/work/Script.cs";

    public Mock<ILanguageHostRegistry> Registry { get; } = new();

    public Mock<ILanguageHost> Host { get; } = new();

    public List<ILanguageHost> Started { get; } = [];

    public List<(ILanguageHost Host, HostExecutionEvent Event)> Events { get; } = [];

    public List<(ILanguageHost Host, IBreakpointHitContext Context)> Hits { get; } = [];

    public ExecutionRequest Request { get; } = new();

    public ScriptHostRunnerFixture(bool supportsDebug = true)
    {
        Registry.Setup(r => r.Create(Language, Request)).Returns(Host.Object);
        Host.Setup(h => h.Supports(LanguageHostCapabilities.Debug)).Returns(supportsDebug);
        Host.Setup(h => h.SourceFilePath).Returns(SourceFilePath);
        Host.Setup(h => h.RunAsync(It.IsAny<string>(), It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()))
            .Callback<string, OutputReceivedHandler, CancellationToken>((_, output, _) => output("ran", OutputKind.StandardOutput))
            .ReturnsAsync(RunResult.Exited(0));
        Host.Setup(h => h.RunDebugAsync(It.IsAny<string>(), It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    public IBreakpointHitContext RaiseBreakpointHitWhileDebugging()
    {
        var context = new Mock<IBreakpointHitContext>().Object;
        Host.Setup(h => h.RunDebugAsync(It.IsAny<string>(), It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()))
            .Callback(() => Host.Raise(h => h.BreakpointHit += null, context))
            .Returns(Task.CompletedTask);
        return context;
    }

    public Exception SetupRunFailure()
    {
        var error = new InvalidOperationException("compile failed");
        Host.Setup(h => h.RunAsync(It.IsAny<string>(), It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(error);
        return error;
    }

    public static ScriptHostRun CreateRun(ExecutionRequest request, bool debug, params (int Line, string? Condition, string? HitCondition)[] breakpoints) =>
        new(Language, request, "Console.WriteLine(1);", debug, breakpoints);

    public ScriptHostCallbacks CreateCallbacks() => new(
        Started.Add,
        (host, @event) => Events.Add((host, @event)),
        (host, context) => Hits.Add((host, context)),
        (_, _, _, _) => { });

    public ScriptHostRunner CreateSut() => new(Registry.Object);
}
