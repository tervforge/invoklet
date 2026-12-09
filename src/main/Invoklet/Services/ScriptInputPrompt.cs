using Invoklet.Contracts;
using Microsoft.Extensions.Logging;

namespace Invoklet.Services;

/// <summary>The input bar of a tab, where a running script's Util.ReadLine or GetSecret is answered.</summary>
internal interface IScriptInputView
{
    /// <summary>The tab was closed: nothing more is sent.</summary>
    bool IsClosed { get; }

    ILanguageHost? RunningHost { get; }

    /// <summary>The cancellation of the current run; none when there is no run.</summary>
    CancellationToken RunToken { get; }

    bool IsPromptVisible { get; }

    string PromptText { get; }

    bool IsPromptMasked { get; }

    /// <summary>Shows the bar, empty and focused, with its input hidden for a password.</summary>
    void ShowPrompt(string label, bool masked);

    /// <summary>Hides the bar and clears its text.</summary>
    void HidePrompt();

    /// <summary>Shows the sent line in the results, as the script's own output would be.</summary>
    void EchoInput(string text);

    void ShowError(Exception error);
}

/// <summary>
/// A running script asking for input: the prompt, then sending the answer to the script. An answer belongs to its
/// prompt and run, so one that a newer prompt, a stop or another run overtook is not sent or echoed; a password is never
/// echoed, and a failure to send it is reported without its text.
/// </summary>
internal sealed class ScriptInputPrompt(IScriptInputView view, RunLifecycle run, ILogger logger)
{
    private long _revision;
    private int _generation;

    /// <summary>Called on the UI thread for each request of the script.</summary>
    public void Show(string? prompt, bool isPassword)
    {
        if (view.IsClosed) return;
        ++_revision;
        _generation = run.RunGeneration;
        view.ShowPrompt(string.IsNullOrEmpty(prompt) ? "Input:" : prompt, isPassword);
    }

    public void Hide()
    {
        ++_revision;
        view.HidePrompt();
    }

    public async Task SubmitAsync()
    {
        if (view.IsClosed || !view.IsPromptVisible || view.RunningHost is not { } host) return;

        var text = view.PromptText;
        var isPassword = view.IsPromptMasked;
        var generation = _generation;
        var cancellation = view.RunToken;
        Hide(); // Consumes this prompt before the first await and clears its text.
        var revision = _revision;
        try
        {
            // Cancel/Dispose can win the race between consuming the prompt and starting the host
            // write. Do not send a stale value even if the host happens to ignore cancellation.
            if (!IsCurrent()) return;
            await host.SendInputAsync(text, cancellation);
            if (IsCurrent() && !isPassword) view.EchoInput(text);
        }
        catch (Exception ex)
        {
            if (!IsCurrent()) return;
            // A stream exception can contain the submitted value. Report only its type, never its
            // message or exception object, so passwords cannot reach logs or the results panel.
            logger.LogError("Sending script input failed ({ErrorType})", ex.GetType().Name);
            view.ShowError(new IOException("Could not send input to the script. Stop and run it again."));
        }

        bool IsCurrent() => !view.IsClosed && !cancellation.IsCancellationRequested
            && run.IsCurrent(generation) && revision == _revision && ReferenceEquals(host, view.RunningHost);
    }
}
