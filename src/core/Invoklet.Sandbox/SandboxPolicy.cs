namespace Invoklet.Sandbox;

/// <summary>
/// What a sandboxed process may do. Immutable, and everything is denied unless the policy names it: no file, no
/// child process, no network and no limit is granted by default. Build one with <see cref="SandboxPolicyBuilder"/>,
/// which normalizes every path, or start from <see cref="DenyAll"/>.
/// </summary>
/// <remarks>The module knows no Invoklet macros such as <c>$(CurrentQueryPath)</c>: the caller expands them before it
/// adds a path. Paths are absolute, without <c>..</c>, with links resolved where they exist.</remarks>
public sealed class SandboxPolicy
{
    /// <summary>The policy that grants nothing.</summary>
    public static SandboxPolicy DenyAll { get; } = new([], [], ProcessAccess.None, [], NetworkAccess.None, null, null, null);

    internal SandboxPolicy(
        IReadOnlyList<string> readPaths, IReadOnlyList<string> writePaths, ProcessAccess processAccess,
        IReadOnlyList<string> allowedPrograms, NetworkAccess network, long? memoryLimitBytes, int? processLimit,
        TimeSpan? timeLimit)
    {
        ReadPaths = readPaths;
        WritePaths = writePaths;
        ProcessAccess = processAccess;
        AllowedPrograms = allowedPrograms;
        Network = network;
        MemoryLimitBytes = memoryLimitBytes;
        ProcessLimit = processLimit;
        TimeLimit = timeLimit;
    }

    /// <summary>Files and folders the process may read (a folder with everything under it).</summary>
    public IReadOnlyList<string> ReadPaths { get; }

    /// <summary>Files and folders the process may read and write, create in and delete from.</summary>
    public IReadOnlyList<string> WritePaths { get; }

    /// <summary>Whether the process may start other processes.</summary>
    public ProcessAccess ProcessAccess { get; }

    /// <summary>The programs it may start when <see cref="ProcessAccess"/> is <see cref="Invoklet.Sandbox.ProcessAccess.Listed"/>; empty
    /// otherwise.</summary>
    public IReadOnlyList<string> AllowedPrograms { get; }

    /// <summary>Whether the process may use the network, loopback included.</summary>
    public NetworkAccess Network { get; }

    /// <summary>The most memory the process and its children may commit, or null for no limit.</summary>
    public long? MemoryLimitBytes { get; }

    /// <summary>The most processes that may run at once in the sandbox, the first one included, or null for no limit.</summary>
    public int? ProcessLimit { get; }

    /// <summary>How long the process may run before the sandbox kills it with its children, or null for no limit.</summary>
    public TimeSpan? TimeLimit { get; }
}

/// <summary>Whether a sandboxed process may start other processes.</summary>
public enum ProcessAccess
{
    /// <summary>No child processes at all.</summary>
    None,

    /// <summary>Only the programs in <see cref="SandboxPolicy.AllowedPrograms"/>.</summary>
    Listed,

    /// <summary>Any program the process can otherwise read and run.</summary>
    Any,
}

/// <summary>Whether a sandboxed process may use the network.</summary>
public enum NetworkAccess
{
    /// <summary>No sockets to any address, loopback included.</summary>
    None,

    /// <summary>The network as the user has it.</summary>
    All,
}
