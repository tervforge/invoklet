using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.MacOS;

/// <summary>Turns a <see cref="SandboxPolicy"/> into what the launcher applies on macOS.</summary>
internal static class MacLauncherPolicy
{
    /// <param name="policy">What the caller granted.</param>
    /// <param name="program">The real path of the program to start, which may always run.</param>
    /// <param name="workingFolder">The real path of the folder the program starts in, whose names it may list:
    /// getcwd opens it on macOS. Null lists nothing.</param>
    public static LauncherPolicy Create(SandboxPolicy policy, string program, string? workingFolder = null)
    {
        var network = policy.Network == NetworkAccess.All;
        var read = new List<string>(MacBaseProfile.Read);
        if (network)
            read.AddRange(MacBaseProfile.NetworkRead);
        read.AddRange(policy.ReadPaths);

        var execute = new List<string> { program };
        switch (policy.ProcessAccess)
        {
            case ProcessAccess.Listed:
                execute.AddRange(policy.AllowedPrograms);
                break;
            case ProcessAccess.Any:
                // Any program it may read: the system's own programs and every folder or file the policy lets it read.
                execute.AddRange(["/bin", "/usr/bin", "/usr/libexec"]);
                execute.AddRange(policy.ReadPaths);
                break;
        }

        return new LauncherPolicy
        {
            Version = LauncherPolicy.CurrentVersion,
            Read = [.. read.Distinct(StringComparer.Ordinal)],
            Write = [.. MacBaseProfile.Write.Concat(policy.WritePaths).Distinct(StringComparer.Ordinal)],
            List = workingFolder is null ? [] : [workingFolder],
            Execute = [.. execute.Distinct(StringComparer.Ordinal)],
            Processes = policy.ProcessAccess != ProcessAccess.None,
            Network = network,
            // macOS does not enforce RLIMIT_DATA; the managed heap limit is the memory limit there.
            DataLimitBytes = null,
        };
    }
}
