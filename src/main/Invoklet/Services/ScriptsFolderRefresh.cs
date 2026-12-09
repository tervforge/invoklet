using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace Invoklet.Services;

/// <summary>
/// Keeps the scripts folder's tree current. Each walk gets a version and only the latest requested walk is applied or
/// reported, so an older walk finishing late can't overwrite a newer tree, nor bring back a stale one after a newer walk
/// failed and kept the previous tree. A folder that stays unreadable is reported once, until a walk succeeds again.
/// File watcher events are debounced: a save or rename raises several, and the tree is rebuilt once they settle.
/// </summary>
internal sealed class ScriptsFolderRefresh(
    Func<CancellationToken, Task<IReadOnlyList<FileSystemItem>>> walk,
    Action<IReadOnlyList<FileSystemItem>> apply,
    Action<Exception> reportFailure,
    ILogger logger,
    IDispatcher dispatcher,
    TimeSpan debounce) : IDisposable
{
    private readonly CancellationTokenSource _disposeCts = new();
    private volatile int _debounceVersion;
    private int _version;
    private bool _failureReported;
    private bool _disposed;

    /// <summary>Walks the folder again. Never throws: a failed walk keeps the previous tree.</summary>
    public async Task RefreshAsync()
    {
        if (_disposed) return;
        var version = ++_version;
        IReadOnlyList<FileSystemItem> items;
        try
        {
            items = await walk(_disposeCts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "File tree refresh failed");
            if (_disposed || version != _version || _failureReported) return;
            _failureReported = true;
            reportFailure(ex);
            return;
        }

        if (_disposed || version != _version) return;
        _failureReported = false;
        apply(items);
    }

    /// <summary>A watcher event: once no newer one arrived for the debounce, refreshes on the UI thread and then calls
    /// <paramref name="refreshed"/>.</summary>
    public void Debounce(Action refreshed)
    {
        var version = Interlocked.Increment(ref _debounceVersion);
        // Synchronously: with no debounce the refresh is posted at once, otherwise from the timer's thread.
        Task.Delay(debounce).ContinueWith(_ =>
        {
            if (_debounceVersion == version)
                dispatcher.Post(() =>
                {
                    _ = RefreshAsync();
                    if (!_disposed) refreshed();
                });
        }, TaskContinuationOptions.ExecuteSynchronously);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _disposeCts.Cancel();
        _disposeCts.Dispose();
    }
}
