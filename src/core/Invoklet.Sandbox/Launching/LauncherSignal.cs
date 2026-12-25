using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Launching;

/// <summary>Stops a whole run on Linux and macOS. The launcher stays the parent of the program, which leads a process
/// group of its own; SIGTERM to the launcher makes it kill that group, which reaches every process of the run, also those
/// whose parent has gone. The launcher kills the group itself when the program exits.</summary>
internal static partial class LauncherSignal
{
    private const int Sigterm = 15;

    /// <summary>Asks the launcher <paramref name="launcher"/> to stop the run. The host only calls this while it has
    /// not seen the launcher exit, so the id still belongs to the launcher.</summary>
    public static void Stop(int launcher) => _ = KillNative(launcher, Sigterm);

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static partial int KillNative(int pid, int signal);
}
