using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Launcher;

/// <summary>Turns the confined launcher's process into another program with <c>execve</c>, handing on only what the
/// program should get.</summary>
internal static partial class Exec
{
    private const long CloseRangeSyscall = 436; // The same on x64 and arm64.
    private const int CloseRangeCloexec = 4;
    private const nuint MacFioclex = 0x20006601;
    private const int Sigpipe = 13;

    /// <summary>Marks every file descriptor but stdin, stdout and stderr close-on-exec, so the program gets none of what
    /// the host, or whatever started the host, left open. Run before confinement: on macOS it lists /dev/fd.</summary>
    public static void KeepOnlyStandardStreams()
    {
        if (OperatingSystem.IsLinux())
        {
            // close_range came in Linux 5.11, before Landlock (5.13).
            if (Linux.LibC.Syscall(CloseRangeSyscall, 3, unchecked((nint)uint.MaxValue), CloseRangeCloexec) < 0)
                throw new LauncherException($"Could not close the inherited file descriptors: {Linux.LibC.LastError()}");
            return;
        }
        foreach (var entry in Directory.GetFileSystemEntries("/dev/fd"))
        {
            // ioctl, not the variadic fcntl, whose argument Apple's arm64 calling convention passes on the stack.
            if (int.TryParse(Path.GetFileName(entry), out var descriptor) && descriptor > 2)
                _ = Ioctl(descriptor, MacFioclex);
        }
    }

    /// <summary>Puts SIGPIPE back to its default: the .NET runtime of the launcher ignores it, and an ignored signal
    /// stays ignored across execve, so a program writing into a closed pipe would otherwise go on instead of
    /// stopping.</summary>
    public static void ResetSignals() => _ = Signal(Sigpipe, 0 /* SIG_DFL */);

    /// <summary>Runs <paramref name="program"/> in place of this process with <paramref name="argv"/> as its argument
    /// vector (its first item is the program's own name) and <paramref name="environment"/> (NAME=value entries) as its
    /// whole environment. Returns errno only if that failed.</summary>
    public static unsafe int Replace(string program, IReadOnlyList<string> argv, IReadOnlyList<string> environment)
    {
        var path = Marshal.StringToCoTaskMemUTF8(program);
        var vector = ToVector(argv);
        var variables = ToVector(environment);
        try
        {
            fixed (nint* arguments = vector)
            fixed (nint* environmentPointer = variables)
                _ = ExecVe((byte*)path, arguments, environmentPointer);
            return Marshal.GetLastPInvokeError();
        }
        finally
        {
            foreach (var item in vector.Concat(variables))
                Marshal.FreeCoTaskMem(item);
            Marshal.FreeCoTaskMem(path);
        }
    }

    /// <summary>A null-terminated array of UTF-8 strings, as execve takes them.</summary>
    public static nint[] ToVector(IReadOnlyList<string> items)
    {
        var vector = new nint[items.Count + 1];
        for (int i = 0; i < items.Count; i++)
            vector[i] = Marshal.StringToCoTaskMemUTF8(items[i]);
        return vector;
    }

    [LibraryImport("libc", EntryPoint = "execve", SetLastError = true)]
    private static unsafe partial int ExecVe(byte* path, nint* argv, nint* envp);

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static partial int Ioctl(int descriptor, nuint request);

    [LibraryImport("libc", EntryPoint = "signal")]
    private static partial nint Signal(int signal, nint handler);
}
