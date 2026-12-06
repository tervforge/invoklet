using System.Collections.Concurrent;
using Invoklet.Contracts.Connections;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Contracts.Models;
using Invoklet.Services;
using Microsoft.Extensions.Logging;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

// The editor services record each context they are given. The UI thread is the test's own: what the refresher sends
// there runs at once and is counted.
internal sealed class IntelliSenseContextRefresherFixture
{
    private TaskCompletionSource? _held;

    public Mock<IIntelliSenseService> IntelliSense { get; } = new();

    public Mock<ILogger> Logger { get; } = new();

    public ConcurrentQueue<ExecutionRequest> Applied { get; } = new();

    public ConcurrentQueue<CancellationToken> Tokens { get; } = new();

    public int UiCalls;

    public int Analyses;

    public IntelliSenseContextRefresherFixture()
    {
        IntelliSense.Setup(s => s.ApplyExecutionContextAsync(It.IsAny<ExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (ExecutionRequest request, CancellationToken token) =>
            {
                Tokens.Enqueue(token);
                if (_held is { } held) await held.Task;
                token.ThrowIfCancellationRequested();
                Applied.Enqueue(request);
            });
    }

    /// <summary>The next contexts wait in the editor services until the returned source is completed.</summary>
    public TaskCompletionSource HoldApplying() => _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public void SetupApplyFailure(Exception error) =>
        IntelliSense.Setup(s => s.ApplyExecutionContextAsync(It.IsAny<ExecutionRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(error);

    public static ExecutionRequest CreateRequest(string reference) => new() { References = [reference] };

    public static GeneratedConnections CreateConnections() => new("public sealed class Stock { }", [], []);

    public void AnalyzeAgain() => Interlocked.Increment(ref Analyses);

    public IntelliSenseContextRefresher CreateSut() => new(IntelliSense.Object, TimeSpan.Zero, action =>
    {
        Interlocked.Increment(ref UiCalls);
        action();
        return Task.CompletedTask;
    }, Logger.Object);
}
