using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Launcher.Linux;

/// <summary>The system call numbers the seccomp filter names, which differ between x64 and arm64.</summary>
internal sealed class SyscallTable
{
    /// <summary>The audit architecture the filter checks first, so calls made in another ABI are refused.</summary>
    public required uint AuditArchitecture { get; init; }

    /// <summary>Whether the x32 ABI shares this architecture's number space (x64 only).</summary>
    public bool HasX32 { get; init; }

    /// <summary>Calls a script never needs: tracing and reading other processes, mounts, namespaces, BPF, kernel keys,
    /// io_uring (which runs file and socket work past seccomp), kernel modules, file handles; and leaving the process
    /// group the launcher starts the program in (setpgid, setsid), so every process of the run can be stopped at once.</summary>
    public required uint[] AlwaysDenied { get; init; }

    /// <summary>Calls that change a file's mode, owner, times or extended attributes, by path or by descriptor. Landlock
    /// does not cover them at all, so without this a script could change them on any file it can see.</summary>
    public required uint[] ChangeMetadata { get; init; }

    public required uint Clone { get; init; }

    public required uint Clone3 { get; init; }

    /// <summary>fork and vfork; empty on arm64, where glibc forks through clone.</summary>
    public required uint[] Fork { get; init; }

    public required uint Socket { get; init; }

    public required uint Truncate { get; init; }

    public required uint Kill { get; init; }

    public required uint Tkill { get; init; }

    public required uint Tgkill { get; init; }

    public required uint RtSigqueueinfo { get; init; }

    public required uint RtTgsigqueueinfo { get; init; }

    public required uint PidfdSendSignal { get; init; }

    /// <summary>Calls that change another process's limits or scheduling and check only that it belongs to the same
    /// user, which Landlock does not scope: prlimit64, sched_setparam, sched_setscheduler, sched_setaffinity and
    /// sched_setattr, whose first argument is the target. The filter lets them act on the caller only.</summary>
    public required uint[] TargetFirst { get; init; }

    /// <summary>setpriority(which, who, ...): allowed only for the caller itself.</summary>
    public required uint Setpriority { get; init; }

    /// <summary>ioprio_set(which, who, ...): allowed only for the caller itself.</summary>
    public required uint IoprioSet { get; init; }

    public required uint Socketpair { get; init; }

    /// <summary>inotify_add_watch, fanotify_init and fanotify_mark: a watch shows the names of files created or opened
    /// in a folder that Landlock does not let the process read.</summary>
    public required uint[] Watch { get; init; }

    public static SyscallTable ForCurrentArchitecture() => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 => X64,
        Architecture.Arm64 => Arm64,
        var other => throw new LauncherException($"The sandbox does not support the {other} architecture."),
    };

    private static SyscallTable X64 { get; } = new()
    {
        AuditArchitecture = 0xC000003E,
        HasX32 = true,
        // ptrace, process_vm_readv, process_vm_writev, mount, umount2, pivot_root, chroot, unshare, setns, bpf,
        // perf_event_open, keyctl, add_key, request_key, io_uring_setup, io_uring_enter, io_uring_register,
        // kexec_load, init_module, finit_module, delete_module, name_to_handle_at, open_by_handle_at, userfaultfd,
        // setpgid, setsid.
        AlwaysDenied = [101, 310, 311, 165, 166, 155, 161, 272, 308, 321, 298, 250, 248, 249, 425, 426, 427, 246, 175,
            313, 176, 303, 304, 323, 109, 112],
        // chmod, fchmod, chown, fchown, lchown, utime, utimes, futimesat, fchownat, fchmodat, utimensat, fchmodat2,
        // setxattr, lsetxattr, fsetxattr, removexattr, lremovexattr, fremovexattr, setxattrat, removexattrat.
        ChangeMetadata = [90, 91, 92, 93, 94, 132, 235, 261, 260, 268, 280, 452, 188, 189, 190, 197, 198, 199, 463, 466],
        Clone = 56,
        Clone3 = 435,
        Fork = [57, 58],
        Socket = 41,
        Truncate = 76,
        Kill = 62,
        Tkill = 200,
        Tgkill = 234,
        RtSigqueueinfo = 129,
        RtTgsigqueueinfo = 297,
        PidfdSendSignal = 424,
        // prlimit64, sched_setparam, sched_setscheduler, sched_setaffinity, sched_setattr.
        TargetFirst = [302, 142, 144, 203, 314],
        Setpriority = 141,
        IoprioSet = 251,
        Socketpair = 53,
        // inotify_add_watch, fanotify_init, fanotify_mark.
        Watch = [254, 300, 301],
    };

    private static SyscallTable Arm64 { get; } = new()
    {
        AuditArchitecture = 0xC00000B7,
        // The same calls as on x64, in arm64 numbers.
        AlwaysDenied = [117, 270, 271, 40, 39, 41, 51, 97, 268, 280, 241, 219, 217, 218, 425, 426, 427, 104, 105, 273,
            106, 264, 265, 282, 154, 157],
        // fchmod, fchmodat, fchownat, fchown, utimensat, fchmodat2, setxattr, lsetxattr, fsetxattr, removexattr,
        // lremovexattr, fremovexattr, setxattrat, removexattrat; arm64 has no older forms of these.
        ChangeMetadata = [52, 53, 54, 55, 88, 452, 5, 6, 7, 14, 15, 16, 463, 466],
        Clone = 220,
        Clone3 = 435,
        Fork = [],
        Socket = 198,
        Truncate = 45,
        Kill = 129,
        Tkill = 130,
        Tgkill = 131,
        RtSigqueueinfo = 138,
        RtTgsigqueueinfo = 240,
        PidfdSendSignal = 424,
        TargetFirst = [261, 118, 119, 122, 274],
        Setpriority = 140,
        IoprioSet = 30,
        Socketpair = 199,
        Watch = [27, 262, 263],
    };
}
