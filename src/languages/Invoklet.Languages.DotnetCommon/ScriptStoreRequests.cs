using System.Text;
using Invoklet.Contracts;
using Invoklet.Secrets;
using Microsoft.Extensions.Logging;

namespace Invoklet.Languages.DotnetCommon;

/// <summary>The host of a running script, as seen by <see cref="ScriptStoreRequests"/>.</summary>
internal interface IScriptStoreHost
{
    /// <summary>The script's stdin; none once it ended.</summary>
    Stream? ScriptInput { get; }

    /// <summary>The cancellation of the current run.</summary>
    CancellationToken RunToken { get; }

    Func<string, string?>? SecretReader { get; }
    Action<string, string?>? SecretSaver { get; }
    Func<SecretAccess, string?, CancellationToken, Task<bool>>? ScriptSecretSaver { get; }
    Func<SecretAccess, CancellationToken, Task<bool>>? SecretAccessApprover { get; }
    Func<string, string?>? PathReader { get; }

    /// <summary>What the script asks of the secret <paramref name="name"/>, for the user to allow.</summary>
    SecretAccess RequestSecretAccess(string name, bool isSave);
}

/// <summary>
/// Answers a running script's Util.GetSecret, SetSecret and GetPath on its stdin. The stores are read and written here,
/// so their key stays in this process, and the script gets only the one value it names. A GetSecret that finds nothing
/// leaves the secret pending, so the user's answer to the prompt that follows is kept for next time.
/// </summary>
internal sealed class ScriptStoreRequests(IScriptStoreHost host, ILogger logger)
{
    // The secret the script is asking for (Util.GetSecret found none), to keep with the answer.
    private string? _pendingSecret;

    /// <summary>
    /// Starts answering <paramref name="request"/> when it is for a store; false for one the user answers. The
    /// <paramref name="answering"/> task never fails: what goes wrong is told to the script.
    /// </summary>
    public bool TryAnswer(ScriptInputRequest request, out Task answering)
    {
        Task? store = request switch
        {
            { Path: { } path, Read: true } => AnswerPathAsync(path),
            { Secret: { } name, Read: true } => AnswerSecretAsync(name),
            { Secret: { } name } when request.Value is not null || request.Remove => KeepSecretAsync(name, request.Value),
            _ => null,
        };
        answering = store ?? Task.CompletedTask;
        if (store is not null) return true;
        _pendingSecret = request.Secret;
        return false;
    }

    /// <summary>
    /// Keeps the user's answer as the pending secret before the script gets it, so it is there next time. An empty
    /// answer is no secret (the script reports it missing), so nothing is kept.
    /// </summary>
    public async Task KeepAnswerAsync(string text, CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _pendingSecret, null) is not { } secret || text.Length == 0) return;
        try
        {
            await SaveSecretAsync(secret, text, isSave: false, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The script still gets its value; only keeping it for next time failed.
            logger.LogWarning(ex, "Could not keep the secret '{Name}' in the Secret Store", secret);
        }
    }

    // Util.GetSecret: 1 and the value, 0 for none, 2 and why the store can't be read (Base64 after the digit), or 3 when the user
    // didn't let the script read it.
    private async Task AnswerSecretAsync(string name)
    {
        if (host.ScriptInput is not { } stream) return;
        string answer;
        try
        {
            answer = !await MayReadSecretAsync(name) ? "3"
                : await Task.Run(() => host.SecretReader?.Invoke(name)) is { } value ? "1" + Base64(value)
                : "0";
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the secret '{Name}' from the Secret Store", name);
            answer = "2" + Base64($"Invoklet's Secret Store can't be read: {ex.Message}");
        }
        await AnswerAsync(stream, answer);
    }

    private async Task<bool> MayReadSecretAsync(string name)
    {
        if (host.SecretAccessApprover is not { } approve) return true;
        try
        {
            return await approve(host.RequestSecretAccess(name, isSave: false), host.RunToken);
        }
        catch (Exception ex)
        {
            if (ex is not OperationCanceledException)
                logger.LogWarning(ex, "Could not ask whether the script may use the secret '{Name}'", name);
            return false;
        }
    }

    private async Task<bool?> SaveSecretAsync(string name, string? value, bool isSave, CancellationToken cancellationToken)
    {
        if (host.ScriptSecretSaver is { } saveScriptSecret)
            return await saveScriptSecret(host.RequestSecretAccess(name, isSave), value, cancellationToken);
        if (host.SecretSaver is not { } save) return null;
        if (host.SecretAccessApprover is not null) return false;
        await Task.Run(() => save(name, value), cancellationToken);
        return true;
    }

    // Util.SetSecret: 1 for saved, 0 for unavailable or a store error, 3 for denied.
    private async Task KeepSecretAsync(string name, string? value)
    {
        if (host.ScriptInput is not { } stream) return;
        bool? kept = null;
        try
        {
            kept = await SaveSecretAsync(name, value, isSave: true, host.RunToken);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not keep the secret '{Name}' in the Secret Store", name);
        }
        await AnswerAsync(stream, kept is true ? "1" : kept is false ? "3" : "0");
    }

    // Util.GetPath: 1 and the path, 0 for none, 2 and why the store can't be read, or 4 and why the name isn't valid (Base64 after the
    // digit). Reading needs nobody's say: a path is no secret, and the script gets only the one it names.
    private async Task AnswerPathAsync(string name)
    {
        if (host.ScriptInput is not { } stream) return;
        string answer;
        try
        {
            var valid = PathStoreRules.Name(name);
            answer = await Task.Run(() => host.PathReader?.Invoke(valid)) is { } path ? "1" + Base64(path) : "0";
        }
        catch (ArgumentException ex)
        {
            answer = "4" + Base64(ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the path '{Name}' from the Path Store", name);
            answer = "2" + Base64($"Invoklet's Path Store can't be read: {ex.Message}");
        }
        await AnswerAsync(stream, answer);
    }

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private static async Task AnswerAsync(Stream stream, string answer)
    {
        try
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(answer + "\n"));
            await stream.FlushAsync();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // The script ended meanwhile.
        }
    }
}
