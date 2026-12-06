using Invoklet.Contracts.Connections;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Contracts.Models;
using Microsoft.Extensions.Logging;

namespace Invoklet.Services;

/// <summary>
/// Keeps the execution context of a tab's editor services up to date off the UI thread. The connections' code, the
/// contract assembly lookup and the reference resolution take as long as the script's schemas are large, so the editor
/// keeps typing meanwhile. A burst of refreshes is coalesced; one that is overtaken by a newer one is dropped, never
/// applied over it. The text is analysed again once, on the UI thread, only when asked and only for the newest.
/// </summary>
/// <param name="intelliSense">The tab's editor services.</param>
/// <param name="coalesce">How long a refresh waits for a newer one before it starts.</param>
/// <param name="onUiThread">Runs an action on the UI thread; completes when it has run.</param>
/// <param name="logger">Where a failed refresh is reported.</param>
internal sealed class IntelliSenseContextRefresher(
    IIntelliSenseService intelliSense,
    TimeSpan coalesce,
    Func<Action, Task> onUiThread,
    ILogger logger) : IDisposable
{
    private CancellationTokenSource? _current;
    private int _reanalyzePending;

    /// <summary>The latest refresh: complete when it has applied the context and, if it was asked to, the text has been analysed again.</summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>Starts a refresh, cancelling the one in flight.</summary>
    /// <param name="request">The request a run would make, built on the UI thread from copies of the tab's state.</param>
    /// <param name="connections">The code of the script's connections; computed off the UI thread.</param>
    /// <param name="reanalyze">Analyse the text again once the context is applied.</param>
    /// <param name="analyzeAgain">Analyses the text again; called on the UI thread.</param>
    public void Refresh(ExecutionRequest request, Func<GeneratedConnections?> connections, bool reanalyze, Action analyzeAgain)
    {
        if (reanalyze) Interlocked.Exchange(ref _reanalyzePending, 1);
        Interlocked.Exchange(ref _current, null)?.Cancel();
        var refresh = _current = new CancellationTokenSource();
        var token = refresh.Token;
        Completion = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(coalesce, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var generated = connections();
                token.ThrowIfCancellationRequested();
                await intelliSense.ApplyExecutionContextAsync(request with { Connections = generated }, token).ConfigureAwait(false);
                if (Volatile.Read(ref _reanalyzePending) == 1)
                    await onUiThread(() =>
                    {
                        // The classes the script's code refers to are new: analyse it again now rather than at the next keystroke.
                        if (!token.IsCancellationRequested && Interlocked.Exchange(ref _reanalyzePending, 0) == 1)
                            analyzeAgain();
                    }).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Updating the editor's references failed");
            }
            finally
            {
                Interlocked.CompareExchange(ref _current, null, refresh);
                refresh.Dispose();
            }
        });
    }

    /// <summary>Cancels the refresh in flight; a cancelled refresh applies nothing more and does not analyse the text.</summary>
    public void Dispose() => Interlocked.Exchange(ref _current, null)?.Cancel();
}
