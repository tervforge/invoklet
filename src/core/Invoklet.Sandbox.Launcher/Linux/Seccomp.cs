using System.Runtime.InteropServices;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Launcher.Linux;

/// <summary>
/// Closes what Landlock does not cover with a seccomp filter: new processes, sockets, signals to other processes,
/// changes to a file's mode, owner, times and extended attributes, and
/// the calls a script never needs (debugging other processes, mounts, namespaces, kernel keys, io_uring). A denied call
/// returns an error instead of killing the process, so the script sees an ordinary .NET exception. A call made with
/// another architecture's numbers is refused outright.
/// </summary>
internal static unsafe class Seccomp
{
    private const ushort LoadWordAbsolute = 0x20; // BPF_LD | BPF_W | BPF_ABS
    private const ushort JumpEqual = 0x15; // BPF_JMP | BPF_JEQ | BPF_K
    private const ushort JumpSet = 0x45; // BPF_JMP | BPF_JSET | BPF_K
    private const ushort Return = 0x06; // BPF_RET | BPF_K

    private const uint Allow = 0x7FFF0000;
    private const uint KillProcess = 0x80000000;
    private const uint ErrnoBase = 0x00050000;

    private const uint Eperm = 1;
    private const uint Eacces = 13;
    private const uint Enosys = 38;

    private const uint OffsetNumber = 0;
    private const uint OffsetArchitecture = 4;
    private const uint OffsetFirstArgument = 16; // The low half of args[0] on a little-endian machine.

    private const uint CloneThread = 0x00010000;
    // CLONE_NEWNS, NEWCGROUP, NEWUTS, NEWIPC, NEWUSER, NEWPID, NEWNET.
    private const uint CloneNamespaces = 0x00020000 | 0x02000000 | 0x04000000 | 0x08000000 | 0x10000000 | 0x20000000
                                         | 0x40000000;
    private const uint X32SyscallBit = 0x40000000;
    private const uint AfUnix = 1;

    /// <summary>Installs the filter for <paramref name="policy"/>. Needs no_new_privs set first.</summary>
    public static void Apply(LauncherPolicy policy)
    {
        var program = Build(policy, SyscallTable.ForCurrentArchitecture(), LibC.GetPid());
        fixed (Instruction* filter = program)
        {
            var header = new Program { Length = (ushort)program.Length, Filter = filter };
            if (LibC.Prctl(LibC.PrSetSeccomp, 2 /* SECCOMP_MODE_FILTER */, (nuint)(&header), 0, 0) < 0)
                throw new LauncherException($"Could not install the seccomp filter: {LibC.LastError()}");
        }
    }

    /// <summary>The filter, as a straight list of checks: each one loads what it tests, so they never depend on each
    /// other.</summary>
    private static Instruction[] Build(LauncherPolicy policy, SyscallTable table, int selfPid)
    {
        var filter = new List<Instruction>
        {
            Load(OffsetArchitecture),
            Jump(JumpEqual, table.AuditArchitecture, 1, 0),
            Ret(KillProcess),
        };
        if (table.HasX32)
        {
            filter.Add(Load(OffsetNumber));
            filter.Add(Jump(JumpSet, X32SyscallBit, 0, 1));
            filter.Add(Ret(ErrnoBase | Eperm));
        }

        foreach (var number in table.AlwaysDenied)
            Deny(filter, number, Eperm);

        // Landlock cannot tell these apart by folder, so they are refused everywhere, the writable folders included.
        // EPERM is what a file system that cannot store a mode answers, and .NET's File.Copy accepts it.
        foreach (var number in table.ChangeMetadata)
            Deny(filter, number, Eperm);

        // glibc tries clone3 first and falls back to clone, whose flags a filter can read.
        Deny(filter, table.Clone3, Enosys);

        if (policy.Processes)
        {
            Check(filter, table.Clone, [Load(OffsetFirstArgument), Jump(JumpSet, CloneNamespaces, 0, 1),
                Ret(ErrnoBase | Eperm), Ret(Allow)]);
        }
        else
        {
            foreach (var number in table.Fork)
                Deny(filter, number, Eperm);
            // Threads are clone with CLONE_THREAD; anything else would be a new process.
            Check(filter, table.Clone, [Load(OffsetFirstArgument), Jump(JumpSet, CloneThread, 0, 1), Ret(Allow),
                Ret(ErrnoBase | Eperm)]);
        }

        // Unix sockets reach other programs of the user (the session bus, agents) past Landlock, so they stay closed.
        if (policy.Network)
        {
            Check(filter, table.Socket, [Load(OffsetFirstArgument), Jump(JumpEqual, AfUnix, 0, 1),
                Ret(ErrnoBase | Eacces), Ret(Allow)]);
        }
        else
        {
            Deny(filter, table.Socket, Eacces);
        }

        // Before ABI 3 Landlock cannot stop truncate on a path it otherwise lets the process see.
        if (policy.LandlockAbi < 3)
            Deny(filter, table.Truncate, Eperm);

        // From ABI 6 Landlock keeps signals inside the sandbox. Before that, a process that starts nothing may only
        // signal itself; one that may start processes cannot be told apart from its children here, so it keeps them.
        if (policy.LandlockAbi < 6 && !policy.Processes)
        {
            var self = (uint)selfPid;
            Check(filter, table.Kill, OnlySelf(self));
            Check(filter, table.Tgkill, OnlySelf(self));
            Check(filter, table.RtSigqueueinfo, OnlySelf(self));
            Check(filter, table.RtTgsigqueueinfo, OnlySelf(self));
            Deny(filter, table.Tkill, Eperm);
            Deny(filter, table.PidfdSendSignal, Eperm);
        }

        filter.Add(Ret(Allow));
        return [.. filter];
    }

    private static Instruction[] OnlySelf(uint selfPid) =>
        [Load(OffsetFirstArgument), Jump(JumpEqual, selfPid, 0, 1), Ret(Allow), Ret(ErrnoBase | Eperm)];

    private static void Deny(List<Instruction> filter, uint number, uint errno) =>
        Check(filter, number, [Ret(ErrnoBase | errno)]);

    /// <summary>Runs <paramref name="body"/>, which must end in a return on every path, for the call
    /// <paramref name="number"/>, and skips it for any other.</summary>
    private static void Check(List<Instruction> filter, uint number, Instruction[] body)
    {
        filter.Add(Load(OffsetNumber));
        filter.Add(Jump(JumpEqual, number, 0, checked((byte)body.Length)));
        filter.AddRange(body);
    }

    private static Instruction Load(uint offset) => new() { Code = LoadWordAbsolute, Value = offset };

    private static Instruction Jump(ushort code, uint value, byte whenTrue, byte whenFalse) =>
        new() { Code = code, WhenTrue = whenTrue, WhenFalse = whenFalse, Value = value };

    private static Instruction Ret(uint value) => new() { Code = Return, Value = value };

    /// <summary>struct sock_filter.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Instruction
    {
        public ushort Code;
        public byte WhenTrue;
        public byte WhenFalse;
        public uint Value;
    }

    /// <summary>struct sock_fprog.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Program
    {
        public ushort Length;
        public Instruction* Filter;
    }
}
