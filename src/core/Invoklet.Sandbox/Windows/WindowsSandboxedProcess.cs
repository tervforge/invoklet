using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Invoklet.Sandbox.Windows;

/// <summary>A process the Windows sandbox started, with the job object it and its children run in. Killing it ends the
/// whole job; <paramref name="cleanUp"/> runs once it is disposed, after every process of the job has gone, so no
/// process of the run still holds a file of its temporary folder or runs while its grants are removed.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsSandboxedProcess : ISandboxedProcess
{
    /// <summary>The exit code of a process the sandbox killed, by its time limit or by <see cref="Kill"/>.</summary>
    public const uint KilledExitCode = 1;

    /// <summary>How long dispose waits for the job's last process to go; TerminateJobObject does not wait for them.</summary>
    private static readonly TimeSpan JobExitTimeout = TimeSpan.FromSeconds(10);

    private readonly SafeProcessHandle process;
    private readonly JobObject job;
    private readonly AnonymousPipeServerStream input;
    private readonly AnonymousPipeServerStream output;
    private readonly AnonymousPipeServerStream error;
    private readonly Timer? deadline;
    private readonly Action cleanUp;
    private int disposed;

    public WindowsSandboxedProcess(
        SafeProcessHandle process, int id, JobObject job, AnonymousPipeServerStream input,
        AnonymousPipeServerStream output, AnonymousPipeServerStream error, SandboxStartInfo startInfo,
        TimeSpan? timeLimit, Action cleanUp)
    {
        this.process = process;
        this.job = job;
        this.input = input;
        this.output = output;
        this.error = error;
        this.cleanUp = cleanUp;
        Id = id;
        StandardInput = new StreamWriter(input, startInfo.StandardInputEncoding ?? new UTF8Encoding(false), 4096)
        {
            AutoFlush = true,
        };
        StandardOutput = new StreamReader(output, startInfo.StandardOutputEncoding ?? Console.OutputEncoding, true, 4096);
        StandardError = new StreamReader(error, startInfo.StandardErrorEncoding ?? Console.OutputEncoding, true, 4096);
        if (timeLimit is { } limit)
            deadline = new Timer(_ => Kill(), null, limit, Timeout.InfiniteTimeSpan);
    }

    public int Id { get; }

    public StreamWriter StandardInput { get; }

    public StreamReader StandardOutput { get; }

    public StreamReader StandardError { get; }

    public Stream InputStream => input;

    public Stream OutputStream => output;

    public bool HasExited => NativeMethods.WaitForSingleObject(process.DangerousGetHandle(), 0) == NativeMethods.WaitObject0;

    public int ExitCode => NativeMethods.GetExitCodeProcess(process.DangerousGetHandle(), out var code)
        ? unchecked((int)code)
        : throw new InvalidOperationException("The exit code of the sandboxed process could not be read.");

    public void Kill() => job.Terminate(KilledExitCode);

    public Task WaitForExitAsync(CancellationToken cancellationToken)
    {
        if (HasExited)
            return Task.CompletedTask;
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waitHandle = new ProcessWaitHandle(process);
        var registration = ThreadPool.RegisterWaitForSingleObject(
            waitHandle, (_, _) => exited.TrySetResult(), null, Timeout.Infinite, executeOnlyOnce: true);
        var cancellation = cancellationToken.Register(() => exited.TrySetCanceled(cancellationToken));
        return Finish();

        async Task Finish()
        {
            try
            {
                await exited.Task.ConfigureAwait(false);
            }
            finally
            {
                await cancellation.DisposeAsync().ConfigureAwait(false);
                registration.Unregister(null);
                waitHandle.Dispose();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
            return;
        if (deadline is not null)
            await deadline.DisposeAsync().ConfigureAwait(false);
        Kill();
        await WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        var giveUp = DateTime.UtcNow + JobExitTimeout;
        while (job.ActiveProcesses() > 0 && DateTime.UtcNow < giveUp)
        {
            Kill();
            await Task.Delay(50).ConfigureAwait(false);
        }
        job.Dispose();
        DisposeQuietly(StandardInput);
        DisposeQuietly(StandardOutput);
        DisposeQuietly(StandardError);
        process.Dispose();
        // Taking the AppContainer's entries off the access lists can wait on another run's edit and rewrite a whole
        // folder tree, so it runs on a thread of its own and does not hold up a pool thread or the caller's thread.
        await Task.Factory.StartNew(
            cleanUp, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
    }

    // The process has gone, so a stream may be on a broken pipe; closing it must not stop the cleanup.
    private static void DisposeQuietly(IDisposable stream)
    {
        try
        {
            stream.Dispose();
        }
        catch (IOException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    /// <summary>The process handle as a wait handle, without taking ownership of it.</summary>
    private sealed class ProcessWaitHandle : WaitHandle
    {
        public ProcessWaitHandle(SafeProcessHandle process)
        {
            SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false);
        }
    }
}
