using System.Runtime.InteropServices;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Launcher.Linux;

/// <summary>
/// Closes the file system with Landlock: one ruleset that handles every file right the chosen ABI knows, so whatever a
/// rule does not grant is denied, for this process and everything it starts. The rights of a rule depend on whether the
/// path is a folder (everything under it) or a file (that file only).
/// </summary>
internal static unsafe class Landlock
{
    private const ulong Execute = 1UL << 0;
    private const ulong WriteFile = 1UL << 1;
    private const ulong ReadFile = 1UL << 2;
    private const ulong ReadDir = 1UL << 3;
    private const ulong RemoveDir = 1UL << 4;
    private const ulong RemoveFile = 1UL << 5;
    private const ulong MakeChar = 1UL << 6;
    private const ulong MakeDir = 1UL << 7;
    private const ulong MakeReg = 1UL << 8;
    private const ulong MakeSock = 1UL << 9;
    private const ulong MakeFifo = 1UL << 10;
    private const ulong MakeBlock = 1UL << 11;
    private const ulong MakeSym = 1UL << 12;
    private const ulong Refer = 1UL << 13; // ABI 2
    private const ulong Truncate = 1UL << 14; // ABI 3
    private const ulong IoctlDev = 1UL << 15; // ABI 5

    private const ulong ScopeAbstractUnixSocket = 1UL << 0; // ABI 6
    private const ulong ScopeSignal = 1UL << 1; // ABI 6

    private const long CreateRulesetVersion = 1;
    private const int RulePathBeneath = 1;

    /// <summary>The rights that apply to a file, as opposed to a folder; a file rule may hold no others.</summary>
    private const ulong FileRights = Execute | WriteFile | ReadFile | Truncate | IoctlDev;

    private const ulong ReadRights = ReadFile | ReadDir;

    // Everything a writable folder needs, but no running programs from it and no device nodes.
    private const ulong WriteRights = ReadFile | ReadDir | WriteFile | RemoveDir | RemoveFile | MakeDir | MakeReg
                                      | MakeSock | MakeFifo | MakeSym | Refer | Truncate;

    private const ulong ExecuteRights = Execute | ReadFile | ReadDir;

    /// <summary>The Landlock ABI of the running kernel, or 0 when Landlock is off or missing.</summary>
    public static int KernelAbi()
    {
        var abi = LibC.Syscall(LibC.LandlockCreateRuleset, 0, 0, (nint)CreateRulesetVersion);
        return abi < 0 ? 0 : (int)abi;
    }

    /// <summary>Restricts this process to <paramref name="policy"/>. Needs no_new_privs set first.</summary>
    public static void Apply(LauncherPolicy policy)
    {
        var abi = policy.LandlockAbi;
        if (abi < 1)
            throw new LauncherException($"The policy asks for Landlock ABI {abi}; the sandbox needs at least 1.");
        var kernelAbi = KernelAbi();
        if (kernelAbi < abi)
            throw new LauncherException($"The kernel has Landlock ABI {kernelAbi}, but the policy was made for {abi}.");

        var handled = HandledRights(abi);
        var attr = stackalloc ulong[3];
        attr[0] = handled;
        attr[1] = 0; // Network rights stay with seccomp, which also covers UDP and loopback.
        attr[2] = abi >= 6 ? ScopeAbstractUnixSocket | ScopeSignal : 0;
        var size = abi >= 6 ? 3 * sizeof(ulong) : sizeof(ulong);
        var ruleset = (int)LibC.Syscall(LibC.LandlockCreateRuleset, (nint)attr, size, 0);
        if (ruleset < 0)
            throw new LauncherException($"Could not create the Landlock ruleset: {LibC.LastError()}");
        try
        {
            foreach (var path in policy.Read)
                AddRule(ruleset, path, ReadRights, handled);
            foreach (var path in policy.Write)
                AddRule(ruleset, path, WriteRights, handled);
            foreach (var path in policy.Execute)
                AddRule(ruleset, path, ExecuteRights, handled);
            if (LibC.Syscall(LibC.LandlockRestrictSelf, ruleset, 0, 0) < 0)
                throw new LauncherException($"Could not apply the Landlock ruleset: {LibC.LastError()}");
        }
        finally
        {
            _ = LibC.Close(ruleset);
        }
    }

    /// <summary>Every file right the ABI knows: each one becomes denied unless a rule grants it.</summary>
    private static ulong HandledRights(int abi)
    {
        var rights = Execute | WriteFile | ReadFile | ReadDir | RemoveDir | RemoveFile | MakeChar | MakeDir | MakeReg
                     | MakeSock | MakeFifo | MakeBlock | MakeSym;
        if (abi >= 2)
            rights |= Refer;
        if (abi >= 3)
            rights |= Truncate;
        if (abi >= 5)
            rights |= IoctlDev;
        return rights;
    }

    /// <summary>Adds a rule for <paramref name="path"/>. The host resolved every link in it when it made the policy, so
    /// the path is opened without following any: a link found now was put there since, for example by an earlier run
    /// that could write the folder above it, and following it would grant whatever it points to.</summary>
    private static void AddRule(int ruleset, string path, ulong rights, ulong handled)
    {
        var isFolder = true;
        var fd = OpenWithoutLinks(path, LibC.ODirectory);
        if (fd < 0 && Marshal.GetLastPInvokeError() == LibC.Enotdir)
        {
            isFolder = false;
            fd = OpenWithoutLinks(path, 0);
        }
        if (fd < 0)
        {
            var errno = Marshal.GetLastPInvokeError();
            // A path that does not exist grants nothing: there is nothing under it to reach.
            if (errno == LibC.Enoent)
                return;
            if (errno == LibC.Eloop)
                throw new LauncherException($"{path} has a symbolic link in it that was not there when the policy was made.");
            throw new LauncherException($"Could not open {path} for a Landlock rule: {LibC.LastError()}");
        }
        try
        {
            var allowed = rights & handled;
            if (!isFolder)
                allowed &= FileRights;
            var rule = new PathBeneath { AllowedAccess = allowed, ParentFd = fd };
            if (LibC.Syscall(LibC.LandlockAddRule, ruleset, RulePathBeneath, (nint)(&rule), 0) < 0)
                throw new LauncherException($"Could not add the Landlock rule for {path}: {LibC.LastError()}");
        }
        finally
        {
            _ = LibC.Close(fd);
        }
    }

    /// <summary>openat2 with RESOLVE_NO_SYMLINKS; -1 with errno set on failure.</summary>
    private static int OpenWithoutLinks(string path, int flags)
    {
        var how = new OpenHow
        {
            Flags = (ulong)(LibC.OPath | LibC.OCloexec | flags),
            Resolve = 0x04, // RESOLVE_NO_SYMLINKS
        };
        var name = Marshal.StringToCoTaskMemUTF8(path);
        try
        {
            return (int)LibC.Syscall(LibC.Openat2, -100 /* AT_FDCWD */, name, (nint)(&how), sizeof(OpenHow));
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
        }
    }

    /// <summary>struct open_how.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct OpenHow
    {
        public ulong Flags;
        public ulong Mode;
        public ulong Resolve;
    }

    /// <summary>struct landlock_path_beneath_attr, which the kernel declares packed.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct PathBeneath
    {
        public ulong AllowedAccess;
        public int ParentFd;
    }
}
