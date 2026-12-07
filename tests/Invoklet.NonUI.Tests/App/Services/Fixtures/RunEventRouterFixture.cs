using Avalonia.Threading;
using Invoklet.Contracts;
using Invoklet.Contracts.Models;
using Invoklet.Services;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class RunEventRouterFixture
{
    public RunLifecycle Run { get; } = new();
    public Queue<Action> Posted { get; } = new();
    public Mock<IRunEventView> View { get; } = new();
    public ILanguageHost Host { get; } = Mock.Of<ILanguageHost>();
    public ILanguageHost? RunningHost { get; set; }

    public RunEventRouterFixture() => RunningHost = Host;

    public RunEventRouter CreateSut(out int generation)
    {
        generation = Run.Begin();
        var dispatcher = new Mock<IDispatcher>();
        dispatcher.Setup(d => d.Post(It.IsAny<Action>(), It.IsAny<DispatcherPriority>()))
            .Callback<Action, DispatcherPriority>((action, _) => Posted.Enqueue(action));
        return new RunEventRouter(Run, generation, dispatcher.Object, () => RunningHost, View.Object);
    }

    public void RunPosted()
    {
        while (Posted.TryDequeue(out var action)) action();
    }

    public static HostExecutionEvent Output(string text) => new HostExecutionEvent.Output(text, OutputKind.StandardOutput);
}
