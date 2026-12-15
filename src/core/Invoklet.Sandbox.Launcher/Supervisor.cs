using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Launcher;

/// <summary>
/// The launcher's outer process. It starts its own copy in confined mode as the leader of a new process group, waits
/// for it and, once the program has exited, kills whatever the program left running in that group before it exits with
/// the program's exit code. It waits without reaping the program first, so the program's process id, which is also the
/// group id, stays taken until the kill is done and the signal cannot reach another group. SIGTERM, SIGINT, SIGHUP and
/// SIGQUIT kill the whole group at once; the host stops a run with SIGTERM. So does the host's death, because the time
/// limit is the host's timer and a run must not outlive it: a thread waits on the host's exit, with a pidfd on Linux and
/// kqueue on macOS, and where neither can be had checks four times a second that the host is still this process's
/// parent. The program is also killed by its own id, which the unreaped zombie keeps safe, in case it
/// moved itself out of the group. The outer process is not confined and runs
/// nothing of the script's. The confined processes cannot signal it: Landlock from ABI 6, seccomp or Seatbelt otherwise.
/// The one exception is Landlock before ABI 6 with programs granted, where they can signal any process of the user.
/// </summary>
internal static unsafe partial class Supervisor
{
    private const int Sigkill = 9;
    private const short SpawnSetProcessGroup = 0x02;
    private const short SpawnSetSignalDefaults = 0x04;
    private const short SpawnSetSignalMask = 0x08;
    private const int Eintr = 4;
    private const int ProcessIdType = 1; // P_PID on Linux and macOS.
    private const int Exited = 4; // WEXITED on Linux and macOS.

    // posix_spawnattr_t and sigset_t are 336 and 128 bytes with glibc and a pointer and 4 bytes on macOS.
    private const int AttributesSize = 512;
    private const int SignalSetSize = 128;
    private const int SignalInfoSize = 128;

    private static readonly Lock Gate = new();
    private static readonly TimeSpan HostCheckInterval = TimeSpan.FromMilliseconds(250);

    private static int child;
    private static bool stopping;
    private static bool reaped;

    /// <summary>Runs <paramref name="self"/> with <paramref name="arguments"/> and returns the exit code to exit with:
    /// the program's, or 128 plus the signal that ended it. <paramref name="host"/> is the process id of the host that
    /// started the launcher; the run is killed as soon as it is no longer the launcher's parent.</summary>
    public static int Run(string self, int host, IReadOnlyList<string> arguments)
    {
        if (GetParentPid() != host)
            throw new LauncherException("The host that started the sandbox has already gone.");
        var watcher = new Thread(() => WatchHost(host)) { IsBackground = true, Name = "host watch" };
        watcher.Start();
        PosixSignalRegistration[] registrations =
        [
            PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop),
            PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop),
            PosixSignalRegistration.Create(PosixSignal.SIGHUP, Stop),
            PosixSignalRegistration.Create(PosixSignal.SIGQUIT, Stop),
        ];
        try
        {
            var started = Spawn(self, arguments);
            lock (Gate)
            {
                child = started;
                if (stopping)
                    KillRun();
            }
            ReleaseStandardStreams();

            WaitWithoutReaping(started);
            int status;
            lock (Gate)
            {
                _ = Kill(-started, Sigkill);
                reaped = true;
                status = Reap(started);
            }
            return (status & 0x7F) == 0 ? (status >> 8) & 0xFF : 128 + (status & 0x7F);
        }
        finally
        {
            foreach (var registration in registrations)
                registration.Dispose();
        }
    }

    private static void Stop(PosixSignalContext context)
    {
        context.Cancel = true;
        StopRun();
    }

    private static void StopRun()
    {
        lock (Gate)
        {
            stopping = true;
            if (child > 0 && !reaped)
                KillRun();
        }
    }

    /// <summary>Kills the program's group and the program itself. Called under the lock, before the program is reaped,
    /// so its id cannot have been reused.</summary>
    private static void KillRun()
    {
        _ = Kill(-child, Sigkill);
        _ = Kill(child, Sigkill);
    }

    private static void WatchHost(int host)
    {
        if (WaitForHostExit(host))
        {
            StopRun();
            return;
        }
        while (true)
        {
            Thread.Sleep(HostCheckInterval);
            lock (Gate)
            {
                if (reaped)
                    return;
            }
            if (GetParentPid() != host)
            {
                StopRun();
                return;
            }
        }
    }

    /// <summary>
    /// Blocks until the host has exited, without waking up until then. False, at once, when this system cannot wait
    /// on another process's exit, and the caller falls back to checking the parent. The host is checked to still be
    /// the parent after the wait is set up, so the wait is on the host and not on a process that took its id.
    /// </summary>
    private static bool WaitForHostExit(int host)
    {
        if (OperatingSystem.IsLinux())
        {
            var pidfd = (int)Linux.LibC.Syscall(PidfdOpenSyscall, host, 0, 0);
            if (pidfd < 0)
                return false;
            try
            {
                if (GetParentPid() != host)
                    return true;
                var poll = new PollDescriptor { Descriptor = pidfd, Events = PollIn };
                while (Poll(&poll, 1, -1) < 0)
                {
                    if (Marshal.GetLastPInvokeError() != Eintr)
                        return false;
                }
                return true;
            }
            finally
            {
                _ = Close(pidfd);
            }
        }
        if (OperatingSystem.IsMacOS())
        {
            var queue = KQueue();
            if (queue < 0)
                return false;
            try
            {
                var change = new KEvent
                {
                    Ident = (nuint)host,
                    Filter = EventFilterProcess,
                    Flags = EventAdd | EventOneShot,
                    FilterFlags = NoteExit,
                };
                if (KEventCall(queue, &change, 1, null, 0, null) < 0)
                    return false;
                if (GetParentPid() != host)
                    return true;
                KEvent happened;
                while (KEventCall(queue, null, 0, &happened, 1, null) < 0)
                {
                    if (Marshal.GetLastPInvokeError() != Eintr)
                        return false;
                }
                return true;
            }
            finally
            {
                _ = Close(queue);
            }
        }
        return false;
    }

    private const long PidfdOpenSyscall = 434; // The same on x64 and arm64; Linux 5.3, before Landlock.
    private const short PollIn = 0x1;
    private const short EventFilterProcess = -5; // EVFILT_PROC
    private const ushort EventAdd = 0x1;
    private const ushort EventOneShot = 0x10;
    private const uint NoteExit = 0x80000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct PollDescriptor
    {
        public int Descriptor;
        public short Events;
        public short ReturnedEvents;
    }

    /// <summary>struct kevent on 64-bit macOS.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct KEvent
    {
        public nuint Ident;
        public short Filter;
        public ushort Flags;
        public uint FilterFlags;
        public nint Data;
        public nint UserData;
    }

    [LibraryImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static partial int Poll(PollDescriptor* descriptors, nuint count, int timeout);

    [LibraryImport("libc", EntryPoint = "kqueue", SetLastError = true)]
    private static partial int KQueue();

    [LibraryImport("libc", EntryPoint = "kevent", SetLastError = true)]
    private static partial int KEventCall(int queue, KEvent* changes, int changeCount, KEvent* events, int eventCount,
        void* timeout);

    /// <summary>Starts the confined copy as the leader of a new process group, with every signal at its default, none
    /// blocked and an empty environment.</summary>
    private static int Spawn(string self, IReadOnlyList<string> arguments)
    {
        var attributes = stackalloc byte[AttributesSize];
        var everySignal = stackalloc byte[SignalSetSize];
        var noSignal = stackalloc byte[SignalSetSize];
        Check(SpawnAttributesInit(attributes), "posix_spawnattr_init");
        var path = Marshal.StringToCoTaskMemUTF8(self);
        var argv = Exec.ToVector([self, .. arguments]);
        var environment = Exec.ToVector([]);
        try
        {
            _ = SignalFillSet(everySignal);
            _ = SignalDeleteSet(everySignal, Sigkill);
            _ = SignalDeleteSet(everySignal, OperatingSystem.IsMacOS() ? 17 : 19); // SIGSTOP
            _ = SignalEmptySet(noSignal);
            Check(SpawnAttributesSetFlags(attributes, SpawnSetProcessGroup | SpawnSetSignalDefaults | SpawnSetSignalMask),
                "posix_spawnattr_setflags");
            Check(SpawnAttributesSetProcessGroup(attributes, 0), "posix_spawnattr_setpgroup");
            Check(SpawnAttributesSetSignalDefaults(attributes, everySignal), "posix_spawnattr_setsigdefault");
            Check(SpawnAttributesSetSignalMask(attributes, noSignal), "posix_spawnattr_setsigmask");
            int pid;
            fixed (nint* argumentPointer = argv)
            fixed (nint* environmentPointer = environment)
                Check(PosixSpawn(&pid, (byte*)path, null, attributes, argumentPointer, environmentPointer), "posix_spawn");
            return pid;
        }
        finally
        {
            _ = SpawnAttributesDestroy(attributes);
            foreach (var item in argv)
                Marshal.FreeCoTaskMem(item);
            Marshal.FreeCoTaskMem(path);
        }
    }

    /// <summary>Points stdin, stdout and stderr at /dev/null once the program has its own copies, so the host's reader
    /// sees end of file as soon as the program closes its end, not only when the launcher exits. The program is already
    /// running, so this never fails the run: without /dev/null the streams are simply closed.</summary>
    private static void ReleaseStandardStreams()
    {
        var empty = Open("/dev/null", 2 /* O_RDWR */);
        for (var stream = 0; stream < 3; stream++)
            _ = empty < 0 ? Close(stream) : Dup2(empty, stream);
        if (empty > 2)
            _ = Close(empty);
    }

    /// <summary>Waits until <paramref name="pid"/> has exited and leaves it a zombie, so its id stays taken.</summary>
    private static void WaitWithoutReaping(int pid)
    {
        var info = stackalloc byte[SignalInfoSize];
        var options = Exited | (OperatingSystem.IsMacOS() ? 0x20 : 0x01000000); // WNOWAIT
        while (WaitId(ProcessIdType, (uint)pid, info, options) < 0)
        {
            var errno = Marshal.GetLastPInvokeError();
            if (errno != Eintr)
                throw new LauncherException($"Could not wait for the sandboxed process: {Marshal.GetPInvokeErrorMessage(errno)}");
        }
    }

    private static int Reap(int pid)
    {
        int status;
        while (WaitPid(pid, &status, 0) < 0)
        {
            var errno = Marshal.GetLastPInvokeError();
            if (errno != Eintr)
                throw new LauncherException($"Could not wait for the sandboxed process: {Marshal.GetPInvokeErrorMessage(errno)}");
        }
        return status;
    }

    /// <summary>posix_spawn and its attribute calls return the error number instead of setting errno.</summary>
    private static void Check(int error, string call)
    {
        if (error != 0)
            throw new LauncherException($"Could not start the sandboxed process ({call}): {Marshal.GetPInvokeErrorMessage(error)}");
    }

    [LibraryImport("libc", EntryPoint = "posix_spawn")]
    private static partial int PosixSpawn(int* pid, byte* path, void* fileActions, void* attributes, nint* argv, nint* envp);

    [LibraryImport("libc", EntryPoint = "posix_spawnattr_init")]
    private static partial int SpawnAttributesInit(void* attributes);

    [LibraryImport("libc", EntryPoint = "posix_spawnattr_destroy")]
    private static partial int SpawnAttributesDestroy(void* attributes);

    [LibraryImport("libc", EntryPoint = "posix_spawnattr_setflags")]
    private static partial int SpawnAttributesSetFlags(void* attributes, short flags);

    [LibraryImport("libc", EntryPoint = "posix_spawnattr_setpgroup")]
    private static partial int SpawnAttributesSetProcessGroup(void* attributes, int processGroup);

    [LibraryImport("libc", EntryPoint = "posix_spawnattr_setsigdefault")]
    private static partial int SpawnAttributesSetSignalDefaults(void* attributes, void* signals);

    [LibraryImport("libc", EntryPoint = "posix_spawnattr_setsigmask")]
    private static partial int SpawnAttributesSetSignalMask(void* attributes, void* signals);

    [LibraryImport("libc", EntryPoint = "sigfillset")]
    private static partial int SignalFillSet(void* set);

    [LibraryImport("libc", EntryPoint = "sigemptyset")]
    private static partial int SignalEmptySet(void* set);

    [LibraryImport("libc", EntryPoint = "sigdelset")]
    private static partial int SignalDeleteSet(void* set, int signal);

    [LibraryImport("libc", EntryPoint = "waitid", SetLastError = true)]
    private static partial int WaitId(int idType, uint id, void* info, int options);

    [LibraryImport("libc", EntryPoint = "waitpid", SetLastError = true)]
    private static partial int WaitPid(int pid, int* status, int options);

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static partial int Kill(int pid, int signal);

    [LibraryImport("libc", EntryPoint = "getppid")]
    private static partial int GetParentPid();

    [LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "dup2", SetLastError = true)]
    private static partial int Dup2(int from, int to);

    [LibraryImport("libc", EntryPoint = "close", SetLastError = true)]
    private static partial int Close(int descriptor);
}
