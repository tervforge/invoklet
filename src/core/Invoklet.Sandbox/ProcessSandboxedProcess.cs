using System.ComponentModel;
using System.Diagnostics;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox;

/// <summary>A started <see cref="Process"/> seen as an <see cref="ISandboxedProcess"/>. With a time limit it kills the
/// process and its children when the limit runs out; <paramref name="cleanUp"/> runs once the process is disposed. With
/// <paramref name="launcher"/> the process is the Linux and macOS sandbox launcher, which a kill asks with SIGTERM to
/// stop the program's whole process group; the process tree is killed only if the launcher does not exit in time.</summary>
internal sealed class ProcessSandboxedProcess : ISandboxedProcess
{
    /// <summary>How long dispose waits for the launcher to stop the run before it kills the process tree itself.</summary>
    private static readonly TimeSpan LauncherGrace = TimeSpan.FromSeconds(10);

    private readonly Process process;
    private readonly Timer? deadline;
    private readonly Action? cleanUp;
    private readonly bool launcher;
    private int disposed;

    public ProcessSandboxedProcess(Process process, TimeSpan? timeLimit = null, Action? cleanUp = null, bool launcher = false)
    {
        this.process = process;
        this.cleanUp = cleanUp;
        this.launcher = launcher && !OperatingSystem.IsWindows();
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
        if (Volatile.Read(ref disposed) != 0)
            return;
        if (launcher)
            Stop();
        else
            KillTree();
    }

    public Task WaitForExitAsync(CancellationToken cancellationToken) => process.WaitForExitAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;
        if (deadline is not null)
            await deadline.DisposeAsync().ConfigureAwait(false);
        if (launcher)
        {
            Stop();
            using var grace = new CancellationTokenSource(LauncherGrace);
            try
            {
                await process.WaitForExitAsync(grace.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                KillTree();
            }
        }
        else
        {
            KillTree();
        }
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

    private void Stop()
    {
        try
        {
            if (!process.HasExited)
                LauncherSignal.Stop(Id);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void KillTree()
    {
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
}
