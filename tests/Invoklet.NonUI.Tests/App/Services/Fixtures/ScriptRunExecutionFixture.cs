using Invoklet.Contracts;
using Invoklet.Contracts.Models;
using Invoklet.Format.MdRun;
using Invoklet.Services;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class ScriptRunExecutionFixture
{
    public Mock<ILanguageHostRegistry> Registry { get; } = new();
    public Mock<ILanguageHost> Host { get; } = new();
    public List<ExecutionRequest> Created { get; } = [];
    public List<string> Scripts { get; } = [];
    public int BreakpointReads { get; private set; }

    public ScriptRunExecutionFixture()
    {
        Registry.Setup(r => r.Create(It.IsAny<string>(), It.IsAny<ExecutionRequest>()))
            .Callback<string, ExecutionRequest>((_, request) => Created.Add(request))
            .Returns(Host.Object);
        Host.Setup(h => h.RunAsync(It.IsAny<string>(), It.IsAny<OutputReceivedHandler>(), It.IsAny<CancellationToken>()))
            .Callback<string, OutputReceivedHandler, CancellationToken>((script, _, _) => Scripts.Add(script))
            .ReturnsAsync(RunResult.Exited(0));
    }

    public ScriptRunExecution CreateSut() => new(new ScriptHostRunner(Registry.Object), null,
        frontMatter => new ExecutionRequest { Kind = frontMatter?.Kind ?? MdRunKind.Statements }, (_, _) => null);

    public static ScriptRunInput Input(bool isSelection = false, MdRunKind kind = MdRunKind.Program) =>
        new("csharp", "Run();", isSelection, Debug: false, new MdRunFrontMatter { Kind = kind }, "script.inv", null, "AB");

    public IReadOnlyList<(int Line, string? Condition, string? HitCondition)> Breakpoints()
    {
        BreakpointReads++;
        return [];
    }

    public static ScriptHostCallbacks Callbacks() => new(_ => { }, (_, _) => { }, (_, _) => { }, (_, _, _, _) => { });
}
