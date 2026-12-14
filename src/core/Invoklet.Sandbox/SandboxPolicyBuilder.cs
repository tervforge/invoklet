namespace Invoklet.Sandbox;

/// <summary>
/// Builds a <see cref="SandboxPolicy"/>. Every grant is explicit; a path is checked and normalized as it is added, so a
/// relative, empty or root path fails at once with a message that names it.
/// </summary>
public sealed class SandboxPolicyBuilder
{
    private readonly ISandboxPathNormalizer _normalizer;
    private readonly List<string> _readPaths = [];
    private readonly List<string> _writePaths = [];
    private readonly List<string> _programs = [];
    private ProcessAccess _processAccess = ProcessAccess.None;
    private NetworkAccess _network = NetworkAccess.None;
    private long? _memoryLimitBytes;
    private int? _processLimit;
    private TimeSpan? _timeLimit;

    /// <summary>A builder whose policy grants nothing until told to.</summary>
    public SandboxPolicyBuilder()
        : this(new SandboxPathNormalizer(new FileSystemLinkResolver()))
    {
    }

    internal SandboxPolicyBuilder(ISandboxPathNormalizer normalizer)
    {
        _normalizer = normalizer;
    }

    /// <summary>Lets the process read <paramref name="path"/>, a file or a folder with everything under it.</summary>
    /// <exception cref="SandboxPolicyException">The path is empty, relative or a root.</exception>
    public SandboxPolicyBuilder AllowRead(string path)
    {
        Add(_readPaths, _normalizer.Normalize(path));
        return this;
    }

    /// <summary>Lets the process read and write <paramref name="path"/>, a file or a folder with everything under it.</summary>
    /// <exception cref="SandboxPolicyException">The path is empty, relative or a root.</exception>
    public SandboxPolicyBuilder AllowWrite(string path)
    {
        Add(_writePaths, _normalizer.Normalize(path));
        return this;
    }

    /// <summary>Lets the process start <paramref name="programPath"/>. Other programs stay denied unless
    /// <see cref="AllowAnyProcess"/> is called.</summary>
    /// <exception cref="SandboxPolicyException">The path is empty, relative or a root.</exception>
    public SandboxPolicyBuilder AllowProgram(string programPath)
    {
        Add(_programs, _normalizer.Normalize(programPath));
        if (_processAccess == ProcessAccess.None)
            _processAccess = ProcessAccess.Listed;
        return this;
    }

    /// <summary>Lets the process start any program it can read.</summary>
    public SandboxPolicyBuilder AllowAnyProcess()
    {
        _processAccess = ProcessAccess.Any;
        return this;
    }

    /// <summary>Lets the process use the network.</summary>
    public SandboxPolicyBuilder AllowNetwork()
    {
        _network = NetworkAccess.All;
        return this;
    }

    /// <summary>Limits the memory the process and its children may commit.</summary>
    /// <exception cref="SandboxPolicyException">The limit is not positive.</exception>
    public SandboxPolicyBuilder LimitMemory(long bytes)
    {
        if (bytes <= 0)
            throw new SandboxPolicyException($"The memory limit must be positive; it is {bytes} bytes.");
        _memoryLimitBytes = bytes;
        return this;
    }

    /// <summary>Limits how many processes may run at once in the sandbox, the first one included.</summary>
    /// <exception cref="SandboxPolicyException">The limit is below 1.</exception>
    public SandboxPolicyBuilder LimitProcesses(int count)
    {
        if (count < 1)
            throw new SandboxPolicyException($"The process limit must be at least 1; it is {count}.");
        _processLimit = count;
        return this;
    }

    /// <summary>The longest time limit: the most a timer can wait, just under 50 days.</summary>
    internal static TimeSpan MaxTimeLimit { get; } = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <summary>Limits how long the process may run, at most just under 50 days.</summary>
    /// <exception cref="SandboxPolicyException">The limit is not positive, or longer than a timer can wait.</exception>
    public SandboxPolicyBuilder LimitTime(TimeSpan time)
    {
        if (time <= TimeSpan.Zero)
            throw new SandboxPolicyException($"The time limit must be positive; it is {time}.");
        if (time > MaxTimeLimit)
            throw new SandboxPolicyException($"The time limit can be at most {MaxTimeLimit}; it is {time}.");
        _timeLimit = time;
        return this;
    }

    /// <summary>The policy as built so far. The builder can go on and build another.</summary>
    public SandboxPolicy Build() => new(
        [.. _readPaths], [.. _writePaths], _processAccess,
        _processAccess == ProcessAccess.Listed ? [.. _programs] : [],
        _network, _memoryLimitBytes, _processLimit, _timeLimit);

    private void Add(List<string> paths, string path)
    {
        if (!paths.Contains(path, _normalizer.PathComparer))
            paths.Add(path);
    }
}
