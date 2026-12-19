namespace Invoklet.Sandbox;

/// <summary>A process a sandbox started. Its standard streams are always redirected. Disposing it kills the process
/// and everything it started, if they still run.</summary>
public interface ISandboxedProcess : IAsyncDisposable
{
    /// <summary>The id of the process the sandbox started: the program itself, or on Linux and macOS the launcher that
    /// supervises it.</summary>
    int Id { get; }

    /// <summary>stdin as a text writer.</summary>
    StreamWriter StandardInput { get; }

    /// <summary>stdout as a text reader, in <see cref="SandboxStartInfo.StandardOutputEncoding"/>.</summary>
    StreamReader StandardOutput { get; }

    /// <summary>stderr as a text reader, in <see cref="SandboxStartInfo.StandardErrorEncoding"/>.</summary>
    StreamReader StandardError { get; }

    /// <summary>Raw stdin, for binary protocols.</summary>
    Stream InputStream { get; }

    /// <summary>Raw stdout, for binary protocols.</summary>
    Stream OutputStream { get; }

    /// <summary>Whether the process has exited.</summary>
    bool HasExited { get; }

    /// <summary>The exit code; valid once <see cref="WaitForExitAsync"/> has completed.</summary>
    int ExitCode { get; }

    /// <summary>Kills the process and every process it started. Does nothing once it has exited.</summary>
    void Kill();

    /// <summary>Waits until the process exits.</summary>
    Task WaitForExitAsync(CancellationToken cancellationToken);
}
