namespace Invoklet.Sandbox;

/// <summary>
/// Starts a process under a <see cref="SandboxPolicy"/>. The same call starts it with isolation or without it, so the
/// caller only chooses which sandbox to use: <see cref="Sandboxes.None"/> for the plain run, or
/// <see cref="Sandboxes.ForCurrentOs"/> for the operating system's own isolation.
/// </summary>
public interface ISandbox
{
    /// <summary>A short name for logs and messages, such as <c>none</c>.</summary>
    string Name { get; }

    /// <summary>False for a sandbox that starts processes as they are and ignores the policy, as
    /// <see cref="Sandboxes.None"/> does; true for one that enforces it.</summary>
    bool Isolates { get; }

    /// <summary>Whether this operating system can enforce every grant and limit of <paramref name="policy"/> here, and
    /// for each one it cannot, why. Starts nothing.</summary>
    SandboxSupport Probe(SandboxPolicy policy);

    /// <summary>Starts the process with its standard input, output and error redirected. Probes first: when anything in
    /// the policy cannot be enforced it starts nothing and throws, rather than run the process with weaker protection.</summary>
    /// <exception cref="SandboxUnsupportedException">The policy cannot be enforced here; the exception says what and why.</exception>
    ISandboxedProcess Start(SandboxStartInfo startInfo, SandboxPolicy policy);
}
