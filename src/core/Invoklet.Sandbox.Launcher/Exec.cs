using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Launcher;

/// <summary>Turns the launcher's process into another program with <c>execv</c>.</summary>
internal static partial class Exec
{
    /// <summary>The exit code of wrong arguments or an unsupported operating system.</summary>
    public const int UsageExitCode = 126;

    /// <summary>The exit code when the program could not be started, as a shell reports it.</summary>
    public const int FailedExitCode = 127;

    /// <summary>Runs <paramref name="program"/> in place of this process with <paramref name="argv"/> as its argument
    /// vector (its first item is the program's own name). Returns errno only if that failed.</summary>
    public static unsafe int Replace(string program, IReadOnlyList<string> argv)
    {
        var path = Marshal.StringToCoTaskMemUTF8(program);
        var vector = new nint[argv.Count + 1];
        try
        {
            for (int i = 0; i < argv.Count; i++)
                vector[i] = Marshal.StringToCoTaskMemUTF8(argv[i]);
            fixed (nint* pointer = vector)
                _ = ExecV((byte*)path, pointer);
            return Marshal.GetLastPInvokeError();
        }
        finally
        {
            foreach (var item in vector)
                Marshal.FreeCoTaskMem(item);
            Marshal.FreeCoTaskMem(path);
        }
    }

    [LibraryImport("libc", EntryPoint = "execv", SetLastError = true)]
    private static unsafe partial int ExecV(byte* path, nint* argv);
}
