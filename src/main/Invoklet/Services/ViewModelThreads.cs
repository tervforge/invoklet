namespace Invoklet.Services;

/// <summary>Where a view model does its slow work, and how it comes back to the thread it was made on.</summary>
public interface IViewModelThreads
{
    /// <summary>Runs <paramref name="work"/> off the view model's thread.</summary>
    Task<T> RunAsync<T>(Func<T> work);

    /// <summary>Runs <paramref name="action"/> on the view model's thread, later.</summary>
    void Post(Action action);
}

/// <summary>The thread pool for the work, and the synchronization context of the view model's thread to come back.</summary>
public sealed class ViewModelThreads(SynchronizationContext? context) : IViewModelThreads
{
    /// <summary>The threads of a view model made on the current thread (the UI thread in the app).</summary>
    public static ViewModelThreads ForCurrentThread() => new(SynchronizationContext.Current);

    public Task<T> RunAsync<T>(Func<T> work) => Task.Run(work);

    // Without a context (no UI thread) the action runs at once, on the caller's thread.
    public void Post(Action action)
    {
        if (context is null) action();
        else context.Post(_ => action(), null);
    }
}
