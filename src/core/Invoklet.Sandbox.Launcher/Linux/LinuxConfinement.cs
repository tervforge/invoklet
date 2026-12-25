using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Launcher.Linux;

/// <summary>
/// Confines the launcher's own process, always in the same order: limits, capabilities, no_new_privs, Landlock,
/// seccomp. The program
/// the launcher then becomes with execv keeps all of it, and so does everything that program starts; none of it can be
/// lifted again.
/// </summary>
internal static class LinuxConfinement
{
    public static void Apply(LauncherPolicy policy)
    {
        SetLimit(LibC.RlimitCore, 0, "core dumps");
        if (policy.DataLimitBytes is { } dataLimit)
            SetLimit(LibC.RlimitData, (ulong)dataLimit, "memory");

        Capabilities.DropAll();

        // Required by Landlock and seccomp for a process without privileges, and stops setuid programs from gaining any.
        if (LibC.Prctl(LibC.PrSetNoNewPrivs, 1, 0, 0, 0) < 0)
            throw new LauncherException($"Could not set no_new_privs: {LibC.LastError()}");

        Landlock.Apply(policy);
        Seccomp.Apply(policy);
    }

    private static void SetLimit(int resource, ulong value, string what)
    {
        var limit = new LibC.Rlimit { Current = value, Maximum = value };
        if (LibC.SetRlimit(resource, limit) < 0)
            throw new LauncherException($"Could not limit {what}: {LibC.LastError()}");
    }
}
