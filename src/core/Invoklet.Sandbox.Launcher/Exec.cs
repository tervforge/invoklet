using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Launcher;

/// <summary>Turns the launcher's process into another program with <c>execve</c>.</summary>
internal static partial class Exec
{
    /// <summary>Makes this process the leader of a new process group whose id is its own. The program and everything
    /// it starts stay in that group, so the host can stop them all with one signal, also after the program itself has
    /// exited.</summary>
    public static void StartProcessGroup()
    {
        if (SetPgid(0, 0) < 0)
        {
            throw new LauncherException(
                $"Could not start a process group: {Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError())}");
        }
    }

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
    private static nint[] ToVector(IReadOnlyList<string> items)
    {
        var vector = new nint[items.Count + 1];
        for (int i = 0; i < items.Count; i++)
            vector[i] = Marshal.StringToCoTaskMemUTF8(items[i]);
        return vector;
    }

    [LibraryImport("libc", EntryPoint = "execve", SetLastError = true)]
    private static unsafe partial int ExecVe(byte* path, nint* argv, nint* envp);

    [LibraryImport("libc", EntryPoint = "setpgid", SetLastError = true)]
    private static partial int SetPgid(int pid, int pgid);
}
