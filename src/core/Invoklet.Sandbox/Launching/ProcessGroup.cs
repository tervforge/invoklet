using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Launching;

/// <summary>Stops a whole run on Linux and macOS: the launcher makes its process the leader of a new process group, and
/// the program and everything it starts stay in it, so one signal to the group reaches them all. That works after the
/// program itself has exited too, when its children have been handed to another parent and no process tree leads to
/// them any more.</summary>
internal static partial class ProcessGroup
{
    private const int Sigkill = 9;

    /// <summary>Kills every process in the group <paramref name="leader"/> started. Does nothing when the group has gone.
    /// The group id stays taken while any process is in the group, so the signal cannot reach another group then; once
    /// the group is empty the id may in principle come back for an unrelated group, which is why the host only does this
    /// for a run it has not yet disposed.</summary>
    public static void Kill(int leader) => _ = KillNative(-leader, Sigkill);

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static partial int KillNative(int pid, int signal);
}
