using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Linux;

/// <summary>Turns a <see cref="SandboxPolicy"/> into what the launcher applies on Linux.</summary>
internal static class LinuxLauncherPolicy
{
    /// <summary>The native memory the runtime itself needs above the managed heap: code, stacks, native libraries.
    /// RLIMIT_DATA is set to the policy's limit plus this, so the limit on all memory is only approximate.</summary>
    public const long RuntimeHeadroomBytes = 256L * 1024 * 1024;

    /// <param name="policy">What the caller granted.</param>
    /// <param name="program">The full path of the program to start, which may always run.</param>
    /// <param name="landlockAbi">The Landlock ABI to use.</param>
    /// <param name="loaders">The dynamic loaders found on this system.</param>
    public static LauncherPolicy Create(SandboxPolicy policy, string program, int landlockAbi, IEnumerable<string> loaders)
    {
        var network = policy.Network == NetworkAccess.All;
        var read = new List<string>(LinuxBaseProfile.Read);
        if (network)
            read.AddRange(LinuxBaseProfile.NetworkRead);
        read.AddRange(policy.ReadPaths);

        var execute = new List<string>(loaders) { program };
        switch (policy.ProcessAccess)
        {
            case ProcessAccess.Listed:
                execute.AddRange(policy.AllowedPrograms);
                break;
            case ProcessAccess.Any:
                // Any program it may read: the libraries' folders and every folder or file the policy lets it read.
                execute.AddRange(LinuxBaseProfile.LoaderFolders);
                execute.AddRange(policy.ReadPaths);
                break;
        }

        return new LauncherPolicy
        {
            Version = LauncherPolicy.CurrentVersion,
            LandlockAbi = landlockAbi,
            Read = [.. read.Distinct(StringComparer.Ordinal)],
            Write = [.. LinuxBaseProfile.Write.Concat(policy.WritePaths).Distinct(StringComparer.Ordinal)],
            Execute = [.. execute.Distinct(StringComparer.Ordinal)],
            Processes = policy.ProcessAccess != ProcessAccess.None,
            Network = network,
            DataLimitBytes = policy.MemoryLimitBytes + RuntimeHeadroomBytes,
        };
    }

    /// <summary>The environment variables that set the managed heap limit, in the hexadecimal the runtime reads.</summary>
    public static IEnumerable<KeyValuePair<string, string>> MemoryEnvironment(SandboxPolicy policy)
    {
        if (policy.MemoryLimitBytes is { } limit)
            yield return new("DOTNET_GCHeapHardLimit", limit.ToString("X", System.Globalization.CultureInfo.InvariantCulture));
    }
}
