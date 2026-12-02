using Invoklet.Contracts;
using Invoklet.NonUI.Tests.Infrastructure;
using Invoklet.Services;
using Invoklet.Services.Preferences;
using Invoklet.Services.Secrets;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Secrets.Fixtures;

// The gate over fake settings; the user's answer to the question is Answer, and every question asked is in Asked. The UI thread is
// Dispatcher: whether the question was asked and the settings saved on it is in AskedOnUiThread and SavedOnUiThread.
internal sealed class SecretAccessGateFixture
{
    public QueuedDispatcher Dispatcher { get; } = new();

    public bool? AskedOnUiThread { get; private set; }

    public bool? SavedOnUiThread { get; private set; }

    public SecretsSettings Settings { get; } = new();

    public Mock<IPreferencesService> Preferences { get; } = new();

    public SecretAccessChoice Answer { get; set; } = SecretAccessChoice.Always;

    public List<(string Script, string Secret, bool IsSave)> Asked { get; } = [];

    // A question still open: the answer comes when the test sets it.
    public TaskCompletionSource<SecretAccessChoice>? OpenQuestion { get; set; }

    // The run is stopped while the question is open, before the user answers.
    public CancellationTokenSource? StoppedWhileAsking { get; set; }

    // The user's answer to a change of a kept secret, and the changes asked about (script, secret, removes).
    public bool AllowChange { get; set; } = true;

    public List<(string Script, string Secret, bool Remove)> ChangesAsked { get; } = [];

    public string ScriptPath { get; } = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "report.inv"));
    private readonly object _run = new();

    // The fingerprint a new execution captures from the version it prepared.
    public string? FileContents { get; set; } = "AAAA";

    public SecretAccessGateFixture()
    {
        Preferences.SetupGet(p => p.Secrets).Returns(Settings);
        Preferences.Setup(p => p.Save()).Callback(() => SavedOnUiThread = Dispatcher.CheckAccess());
    }

    public SecretAccess Request(string secret = "billing", bool isSave = false, bool unsaved = false, SecretChange change = SecretChange.None) =>
        new(unsaved ? null : ScriptPath, secret, isSave, change)
        {
            RunIdentity = _run,
            ScriptFingerprint = unsaved ? null : FileContents,
        };

    public SecretAccessGate CreateSut() => new(Preferences.Object, (script, secret, isSave, token) =>
    {
        Asked.Add((script, secret, isSave));
        AskedOnUiThread = Dispatcher.CheckAccess();
        StoppedWhileAsking?.Cancel();
        if (OpenQuestion is { } open) return open.Task;
        return Task.FromResult(token.IsCancellationRequested ? SecretAccessChoice.Deny : Answer);
    }, (script, secret, remove, _) =>
    {
        ChangesAsked.Add((script, secret, remove));
        return Task.FromResult(AllowChange);
    }, Dispatcher);

    /// <summary>The SHA-256 (hex) of <paramref name="bytes"/>, as the gate keeps a file's contents.</summary>
    public static string HashOf(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
}
