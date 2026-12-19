using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Launcher.Linux;

/// <summary>The libc calls the Linux launcher needs. The kernel interfaces with no libc wrapper (Landlock) go through
/// <c>syscall</c>; its numbers are the same on x64 and arm64.</summary>
internal static partial class LibC
{
    public const long LandlockCreateRuleset = 444;
    public const long LandlockAddRule = 445;
    public const long LandlockRestrictSelf = 446;
    public const long Openat2 = 437;

    public const int PrSetSeccomp = 22;
    public const int PrSetNoNewPrivs = 38;
    public const int PrCapbsetRead = 23;
    public const int PrCapbsetDrop = 24;
    public const int PrCapAmbient = 47;
    public const int PrCapAmbientClearAll = 4;
    public const uint CapabilityVersion3 = 0x20080522;

    public const int OPath = 0x200000;
    public const int OCloexec = 0x80000;

    /// <summary>O_DIRECTORY, which differs between x64 and arm64.</summary>
    public static int ODirectory => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? 0x4000 : 0x10000;

    public const int Enoent = 2;
    public const int Enotdir = 20;
    public const int Eloop = 40;

    public const int RlimitData = 2;
    public const int RlimitCore = 4;

    [LibraryImport("libc", EntryPoint = "syscall", SetLastError = true)]
    public static partial long Syscall(long number, nint first, nint second, nint third);

    [LibraryImport("libc", EntryPoint = "syscall", SetLastError = true)]
    public static partial long Syscall(long number, nint first, nint second, nint third, nint fourth);

    [LibraryImport("libc", EntryPoint = "prctl", SetLastError = true)]
    public static partial int Prctl(int option, nuint second, nuint third, nuint fourth, nuint fifth);

    [LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "close", SetLastError = true)]
    public static partial int Close(int fd);

    [LibraryImport("libc", EntryPoint = "getpid")]
    public static partial int GetPid();

    [LibraryImport("libc", EntryPoint = "setrlimit", SetLastError = true)]
    public static partial int SetRlimit(int resource, in Rlimit limit);

    [LibraryImport("libc", EntryPoint = "capget", SetLastError = true)]
    public static partial int CapGet(ref CapabilityHeader header, Span<CapabilityData> data);

    [LibraryImport("libc", EntryPoint = "capset", SetLastError = true)]
    public static partial int CapSet(ref CapabilityHeader header, ReadOnlySpan<CapabilityData> data);

    [StructLayout(LayoutKind.Sequential)]
    public struct CapabilityHeader
    {
        public uint Version;
        public int Pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CapabilityData
    {
        public uint Effective;
        public uint Permitted;
        public uint Inheritable;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rlimit
    {
        public ulong Current;
        public ulong Maximum;
    }

    /// <summary>The error of the last call as text, for the line the launcher prints.</summary>
    public static string LastError() =>
        $"{Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError())} (errno {Marshal.GetLastPInvokeError()})";
}
