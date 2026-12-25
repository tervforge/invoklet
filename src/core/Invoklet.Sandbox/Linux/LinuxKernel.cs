using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Linux;

/// <summary>The running kernel, asked through the same calls the launcher makes.</summary>
internal sealed partial class LinuxKernel : ILinuxKernel
{
    private const long LandlockCreateRuleset = 444; // The same number on x64 and arm64.
    private const long LandlockCreateRulesetVersion = 1;
    private const int PrGetSeccomp = 21;

    public Architecture Architecture => RuntimeInformation.ProcessArchitecture;

    public int LandlockAbi()
    {
        var abi = Syscall(LandlockCreateRuleset, 0, 0, (nint)LandlockCreateRulesetVersion);
        return abi < 0 ? 0 : (int)abi;
    }

    // PR_GET_SECCOMP fails with EINVAL on a kernel built without seccomp; otherwise it reports the current mode.
    public bool HasSeccompFilter() => Prctl(PrGetSeccomp, 0, 0, 0, 0) >= 0;

    [LibraryImport("libc", EntryPoint = "syscall", SetLastError = true)]
    private static partial long Syscall(long number, nint first, nint second, nint third);

    [LibraryImport("libc", EntryPoint = "prctl", SetLastError = true)]
    private static partial int Prctl(int option, nuint second, nuint third, nuint fourth, nuint fifth);
}
