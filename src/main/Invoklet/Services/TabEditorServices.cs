using Invoklet.Contracts;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Format.MdRun;
using Microsoft.Extensions.Logging;

namespace Invoklet.Services;

/// <summary>
/// Creates the editor services of one tab from its language's module. They are stateful (one workspace and document per
/// instance, as each script can reference different NuGet packages), so every tab gets its own. A tab never waits for
/// them longer than <see cref="Timeout"/> or past its closing: it opens without them, and services that arrive later
/// are disposed here. A language without services, or whose services fail to start, gives none.
/// </summary>
internal sealed class TabEditorServices(ILanguageHostRegistry registry, ILogger? logger)
{
    /// <summary>How long a tab waits for the editor services of its language before it opens without them.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>The services for <paramref name="language"/>; null when there are none, they fail, or the wait ends first.</summary>
    public async Task<IIntelliSenseService?> CreateAsync(MdRunLanguage? language, CancellationToken cancellationToken)
    {
        if (language is not { } known || known == MdRunLanguage.Unknown) return null;
        var id = known.ToLanguageId();

        var work = registry.CreateIntelliSenseAsync(id, cancellationToken);
        // A language's start-up that hangs or ignores the cancellation would otherwise keep the tab, and the splash
        // screen behind it, for ever.
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var finished = await Task.WhenAny(work, Task.Delay(Timeout, timer.Token));
        await timer.CancelAsync(); // the timer of a creation that finished in time must not run on
        if (!ReferenceEquals(finished, work))
        {
            _ = work.ContinueWith(late => DisposeLate(late, id), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            if (!cancellationToken.IsCancellationRequested)
                logger?.LogWarning("The editor services of {Language} were not ready after {Timeout}; the tab opens without them.", id, Timeout);
            return null;
        }

        try
        {
            return await work;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            // A language whose services cannot start must not take the application down: the tab opens as plain text.
            logger?.LogWarning(ex, "The editor services of {Language} could not be created; the tab opens without them.", id);
            return null;
        }
    }

    // What a creation returns after nobody is waiting for it any more. Its failure is logged here: nothing else sees it.
    private void DisposeLate(Task<IIntelliSenseService?> late, string language)
    {
        if (late.IsFaulted)
        {
            logger?.LogWarning(late.Exception, "The editor services of {Language} that arrived late could not be created.", language);
            return;
        }
        if (!late.IsCompletedSuccessfully) return; // cancelled
        try
        {
            late.Result?.Dispose();
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "The editor services of {Language} that arrived late could not be disposed.", language);
        }
    }
}
