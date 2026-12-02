namespace Invoklet.Contracts;

/// <summary>A running script asking for a secret: the script's file (null for one not saved yet), the secret's name, whether it saves one,
/// and whether that save replaces or removes a secret already kept. Answers to missing secrets use read permission.</summary>
public sealed record SecretAccess(string? ScriptPath, string Name, bool IsSave, SecretChange Change = SecretChange.None)
{
    /// <summary>Identity shared by requests from one execution, including scripts without a saved file.</summary>
    public object? RunIdentity { get; init; }

    /// <summary>Fingerprint of the saved script version captured for execution. Null limits approval to this run.</summary>
    public string? ScriptFingerprint { get; init; }
}

/// <summary>The script version and identity shared by connection preparation and execution.</summary>
public sealed class ScriptSecretContext(string? scriptPath, string? fingerprint = null)
{
    public SecretAccess Request(string name, bool isSave = false) =>
        new(scriptPath, name, isSave) { ScriptFingerprint = fingerprint, RunIdentity = this };
}

/// <summary>What a script's save does to a secret already in the store.</summary>
public enum SecretChange
{
    /// <summary>Nothing was kept under the name: a new secret.</summary>
    None,

    /// <summary>The value kept under the name is replaced.</summary>
    Replace,

    /// <summary>The secret kept under the name is removed.</summary>
    Remove,
}
