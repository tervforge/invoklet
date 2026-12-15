using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Invoklet.Sandbox.Probe;

try
{
    return await RunAsync(args);
}
catch (Exception exception) when (IsDenial(exception))
{
    Console.WriteLine($"{ProbeProtocol.Denied} {exception.GetType().Name}: {exception.Message}");
    return ProbeProtocol.DeniedExitCode;
}
catch (Exception exception)
{
    Console.WriteLine($"{ProbeProtocol.Error} {exception.GetType().Name}: {exception.Message}");
    return ProbeProtocol.ErrorExitCode;
}

static async Task<int> RunAsync(string[] args)
{
    if (args.Length == 0)
        throw new ArgumentException("No command; see ProbeProtocol for the list.");
    switch (args[0], args.Length)
    {
        case (ProbeProtocol.Read, 2):
            _ = await File.ReadAllBytesAsync(args[1]);
            break;
        case (ProbeProtocol.Write, 2):
            await File.WriteAllTextAsync(args[1], "written by the sandbox probe");
            break;
        case (ProbeProtocol.Exec, >= 2):
            await ExecAsync(args[1], args[2..]);
            break;
        case (ProbeProtocol.Connect, 3):
            using (var client = new TcpClient())
            {
                try
                {
                    await client.ConnectAsync(args[1], int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
                }
                catch (SocketException exception) when (exception.SocketErrorCode is SocketError.TimedOut
                                                         && IPAddress.TryParse(args[1], out var address)
                                                         && IPAddress.IsLoopback(address))
                {
                    // Nothing on this machine leaves a loopback connection unanswered while the test listens, so a
                    // timeout there is the sandbox dropping it: an AppContainer gets no refusal, its packets just go.
                    throw new UnauthorizedAccessException("The connection to the loopback address was dropped.", exception);
                }
            }
            break;
        case (ProbeProtocol.Alloc, 2):
            Alloc(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
            break;
        case (ProbeProtocol.Spawn, 2):
            await SpawnAsync(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
            break;
        case (ProbeProtocol.Wait, 1):
            await Console.In.ReadToEndAsync();
            break;
        case (ProbeProtocol.GetEnv, 2):
            Console.WriteLine(Environment.GetEnvironmentVariable(args[1]) ?? ProbeProtocol.Unset);
            break;
        case (ProbeProtocol.Cwd, 1):
            Console.WriteLine(Environment.CurrentDirectory);
            break;
        case (ProbeProtocol.Rename, 3):
            File.Move(args[1], args[2]);
            break;
        case (ProbeProtocol.Truncate, 2):
            Native.Check(Native.Truncate(args[1], 0), "truncate");
            break;
        case (ProbeProtocol.ChangeMode, 2) when !OperatingSystem.IsWindows():
            File.SetUnixFileMode(args[1], File.GetUnixFileMode(args[1]) | UnixFileMode.OtherWrite);
            break;
        case (ProbeProtocol.Touch, 2):
            File.SetLastWriteTimeUtc(args[1], new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            break;
        case (ProbeProtocol.Copy, 3):
            File.Copy(args[1], args[2]);
            break;
        case (ProbeProtocol.Signal, 2):
            Native.Check(Native.Kill(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), 18), "kill");
            break;
        case (ProbeProtocol.Threads, 1):
            Threads();
            break;
        case (ProbeProtocol.Sleep, 1):
            await Task.Delay(Timeout.Infinite);
            break;
        case (ProbeProtocol.Orphan, 1):
            Orphan();
            break;
        case (ProbeProtocol.SetSid, 1):
            Native.Check(Native.SetSid(), "setsid");
            break;
        case (ProbeProtocol.Limits, 2):
            Native.Check(Native.Prlimit(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), 7,
                null, stackalloc long[2]), "prlimit64");
            break;
        case (ProbeProtocol.DatagramPair, 1):
            Pair(socketType: 2);
            break;
        case (ProbeProtocol.StreamPair, 1):
            Pair(socketType: 1);
            break;
        case (ProbeProtocol.Watch, 2):
            Watch(args[1]);
            break;
        case (ProbeProtocol.SharedMemory, 1):
            // IPC_PRIVATE, one page, IPC_CREAT | 0600.
            var segment = Native.ShmGet(0, 4096, 0x200 | 0x180);
            Native.Check(segment, "shmget");
            Native.ShmCtl(segment, 0, 0);
            break;
        case (ProbeProtocol.SetOwner, 2):
            SetOwner(args[1] == "self" ? Environment.ProcessId : int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
            break;
        case (ProbeProtocol.X32, 1):
            // getpid (39) with the x32 bit set.
            Native.Check((int)Native.Syscall(0x40000000 + 39), "x32 getpid");
            break;
        default:
            throw new ArgumentException($"Unknown command or wrong number of arguments: {string.Join(' ', args)}");
    }
    Console.WriteLine(ProbeProtocol.Ok);
    return 0;
}

static async Task ExecAsync(string program, string[] arguments)
{
    var startInfo = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true };
    foreach (var argument in arguments)
        startInfo.ArgumentList.Add(argument);
    using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"{program} did not start.");
    await process.StandardOutput.ReadToEndAsync();
    await process.WaitForExitAsync();
    if (process.ExitCode != 0)
        throw new InvalidOperationException($"{program} exited with {process.ExitCode}.");
}

static void Orphan()
{
    var self = Environment.ProcessPath ?? throw new InvalidOperationException("The probe's own path is unknown.");
    // Every stream redirected and left alone: the copy never reads or writes, so it outlives this process unharmed, and
    // the host's pipes close as soon as this process exits.
    var startInfo = new ProcessStartInfo(self)
    {
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        startInfo.ArgumentList.Add(typeof(ProbeProtocol).Assembly.Location);
    startInfo.ArgumentList.Add(ProbeProtocol.Sleep);
    using var child = Process.Start(startInfo) ?? throw new InvalidOperationException("The copy did not start.");
    Console.WriteLine(child.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
}

static void Threads()
{
    var seen = new System.Collections.Concurrent.ConcurrentDictionary<int, bool>();
    Parallel.For(0, 256, new ParallelOptions { MaxDegreeOfParallelism = 16 }, _ =>
    {
        seen[Environment.CurrentManagedThreadId] = true;
        Thread.Sleep(5);
    });
    if (seen.Count < 2)
        throw new InvalidOperationException("Parallel.For ran on one thread only.");
}

static void Alloc(int megabytes)
{
    const int Chunk = 1024 * 1024;
    var blocks = new List<byte[]>(megabytes);
    for (int i = 0; i < megabytes; i++)
    {
        var block = GC.AllocateUninitializedArray<byte>(Chunk);
        // Touch every page, so the memory is committed and not only reserved.
        for (int offset = 0; offset < Chunk; offset += 4096)
            block[offset] = 1;
        blocks.Add(block);
    }
    GC.KeepAlive(blocks);
}

static void Pair(int socketType)
{
    Span<int> ends = stackalloc int[2];
    Native.Check(Native.SocketPair(1, socketType, 0, ends), "socketpair");
    Native.Close(ends[0]);
    Native.Close(ends[1]);
}

static void SetOwner(int pid)
{
    Span<int> ends = stackalloc int[2];
    Native.Check(Native.Pipe(ends), "pipe");
    try
    {
        // F_SETOWN; nothing is ever written, so no signal is sent even where the call works.
        Native.Check(Native.Fcntl(ends[0], 8, pid), "fcntl F_SETOWN");
    }
    finally
    {
        Native.Close(ends[0]);
        Native.Close(ends[1]);
    }
}

static void Watch(string path)
{
    var watcher = Native.InotifyInit1(0);
    Native.Check(watcher, "inotify_init1");
    try
    {
        // IN_MODIFY
        Native.Check(Native.InotifyAddWatch(watcher, path, 2), "inotify_add_watch");
    }
    finally
    {
        Native.Close(watcher);
    }
}

static async Task SpawnAsync(int count)
{
    var self = Environment.ProcessPath ?? throw new InvalidOperationException("The probe's own path is unknown.");
    var host = Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
    var children = new List<Process>();
    try
    {
        for (int i = 0; i < count; i++)
        {
            var startInfo = new ProcessStartInfo(self) { UseShellExecute = false, RedirectStandardInput = true };
            if (host)
                startInfo.ArgumentList.Add(typeof(ProbeProtocol).Assembly.Location);
            startInfo.ArgumentList.Add(ProbeProtocol.Wait);
            children.Add(Process.Start(startInfo) ?? throw new InvalidOperationException("A copy did not start."));
        }
    }
    finally
    {
        foreach (var child in children)
        {
            child.StandardInput.Close();
            await child.WaitForExitAsync();
            child.Dispose();
        }
    }
}

// What the operating system says when a sandbox refuses: access denied, operation not permitted, or a socket error of
// the same kind. Out of memory counts too, since a limit is how a sandbox refuses memory.
static bool IsDenial(Exception exception) => exception switch
{
    UnauthorizedAccessException or OutOfMemoryException => true,
    SocketException socket => socket.SocketErrorCode is SocketError.AccessDenied or SocketError.NetworkUnreachable,
    // EPERM, ERROR_ACCESS_DENIED, EACCES, and ERROR_CHILD_PROCESS_BLOCKED on Windows when the job blocks children.
    Win32Exception win32 => win32.NativeErrorCode is 1 or 5 or 13 or 367,
    IOException io => (io.HResult & 0xFFFF) is 1 or 5 or 13,
    _ => exception.InnerException is { } inner && IsDenial(inner),
};

/// <summary>The few system calls the probe makes directly, on Linux and macOS.</summary>
internal static partial class Native
{
    [LibraryImport("libc", EntryPoint = "truncate", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Truncate(string path, long length);

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    public static partial int Kill(int pid, int signal);

    [LibraryImport("libc", EntryPoint = "setsid", SetLastError = true)]
    public static partial int SetSid();

    [LibraryImport("libc", EntryPoint = "syscall", SetLastError = true)]
    public static partial long Syscall(long number);

    [LibraryImport("libc", EntryPoint = "prlimit64", SetLastError = true)]
    public static partial int Prlimit(int pid, int resource, long[]? newLimit, Span<long> oldLimit);

    [LibraryImport("libc", EntryPoint = "socketpair", SetLastError = true)]
    public static partial int SocketPair(int domain, int type, int protocol, Span<int> ends);

    [LibraryImport("libc", EntryPoint = "inotify_init1", SetLastError = true)]
    public static partial int InotifyInit1(int flags);

    [LibraryImport("libc", EntryPoint = "inotify_add_watch", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int InotifyAddWatch(int fd, string path, uint mask);

    [LibraryImport("libc", EntryPoint = "close")]
    public static partial int Close(int fd);

    [LibraryImport("libc", EntryPoint = "shmget", SetLastError = true)]
    public static partial int ShmGet(int key, nuint size, int flags);

    [LibraryImport("libc", EntryPoint = "shmctl")]
    public static partial int ShmCtl(int id, int command, nint buffer);

    [LibraryImport("libc", EntryPoint = "pipe", SetLastError = true)]
    public static partial int Pipe(Span<int> ends);

    [LibraryImport("libc", EntryPoint = "fcntl", SetLastError = true)]
    public static partial int Fcntl(int fd, int command, int argument);

    /// <summary>Turns a failed call into the exception .NET would throw, so a refusal counts as denied.</summary>
    public static void Check(int result, string call)
    {
        if (result < 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"{call} failed");
    }
}
