namespace Invoklet.Services;

/// <summary>Whether the end of a run is announced through the system, and in which window.</summary>
internal static class RunEndNotice
{
    /// <summary>
    /// Null when the run is not announced: it was cancelled, or an Invoklet window is in front. Otherwise the tab's own window,
    /// or the main window for a tab that isn't selected and so has none.
    /// </summary>
    public static T? Window<T>(bool cancelled, bool anyWindowActive, T? own, T? main) where T : class
        => cancelled || anyWindowActive ? null : own ?? main;
}
