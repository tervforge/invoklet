using System.Runtime.InteropServices;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Launcher.MacOS;

/// <summary>Confines the launcher's own process on macOS: core dumps off, then the Seatbelt profile. The program the
/// launcher then becomes with execv keeps both, and so does everything it starts.</summary>
internal static partial class MacConfinement
{
    private const int RlimitCore = 4;

    public static void Apply(LauncherPolicy policy)
    {
        // macOS does not enforce RLIMIT_DATA, so memory rests on the managed heap limit the module sets.
        var limit = new Rlimit { Current = 0, Maximum = 0 };
        if (SetRlimit(RlimitCore, limit) < 0)
            throw new LauncherException($"Could not turn core dumps off: {Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError())}");
        Seatbelt.Apply(policy);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rlimit
    {
        public ulong Current;
        public ulong Maximum;
    }

    [LibraryImport("libc", EntryPoint = "setrlimit", SetLastError = true)]
    private static partial int SetRlimit(int resource, in Rlimit limit);
}
