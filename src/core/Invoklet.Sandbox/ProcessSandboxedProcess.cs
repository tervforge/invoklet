using System.ComponentModel;
using System.Diagnostics;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox;

/// <summary>A started <see cref="Process"/> seen as an <see cref="ISandboxedProcess"/>. With a time limit it kills the
/// process and its children when the limit runs out; <paramref name="cleanUp"/> runs once the process is disposed. With
/// <paramref name="processGroup"/> the process leads a process group of its own (the launcher starts one), and a kill
/// signals the whole group, which still reaches the children once the process itself has exited.</summary>
internal sealed class ProcessSandboxedProcess : ISandboxedProcess
{
    private readonly Process process;
    private readonly Timer? deadline;
    private readonly Action? cleanUp;
    private readonly bool processGroup;

    public ProcessSandboxedProcess(
        Process process, TimeSpan? timeLimit = null, Action? cleanUp = null, bool processGroup = false)
    {
        this.process = process;
        this.cleanUp = cleanUp;
        this.processGroup = processGroup;
        Id = process.Id;
        if (timeLimit is { } limit)
            deadline = new Timer(_ => Kill(), null, limit, Timeout.InfiniteTimeSpan);
    }

    public int Id { get; }

    public StreamWriter StandardInput => process.StandardInput;

    public StreamReader StandardOutput => process.StandardOutput;

    public StreamReader StandardError => process.StandardError;

    public Stream InputStream => process.StandardInput.BaseStream;

    public Stream OutputStream => process.StandardOutput.BaseStream;

    public bool HasExited => process.HasExited;

    public int ExitCode => process.ExitCode;

    public void Kill()
    {
        if (processGroup && !OperatingSystem.IsWindows())
            ProcessGroup.Kill(Id);
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // It exited between the check and the kill.
        }
        catch (Win32Exception)
        {
            // The process could not be killed, or had already gone.
        }
        catch (AggregateException)
        {
            // Part of the tree could not be killed, or had already gone.
        }
    }

    public Task WaitForExitAsync(CancellationToken cancellationToken) => process.WaitForExitAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (deadline is not null)
            await deadline.DisposeAsync().ConfigureAwait(false);
        Kill();
        try
        {
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
        }
        process.Dispose();
        cleanUp?.Invoke();
    }
}
