namespace Invoklet.Sandbox;

/// <summary>Whether a sandbox can enforce a policy here, and for each part it cannot, why.</summary>
public sealed class SandboxSupport
{
    private SandboxSupport(IReadOnlyList<SandboxGap> gaps)
    {
        Gaps = gaps;
    }

    /// <summary>The answer for a policy the sandbox enforces in full.</summary>
    public static SandboxSupport Supported { get; } = new([]);

    /// <summary>True when nothing in the policy is left unenforced.</summary>
    public bool IsSupported => Gaps.Count == 0;

    /// <summary>The parts of the policy the sandbox cannot enforce here; empty when it can enforce all of them.</summary>
    public IReadOnlyList<SandboxGap> Gaps { get; }

    /// <summary>The answer for a policy with <paramref name="gaps"/> left unenforced.</summary>
    public static SandboxSupport Unsupported(params IEnumerable<SandboxGap> gaps)
    {
        var list = gaps.ToArray();
        return list.Length == 0
            ? throw new ArgumentException("An unsupported policy needs at least one gap.", nameof(gaps))
            : new SandboxSupport(list);
    }
}

/// <summary>One part of a policy a sandbox cannot enforce, with the reason for the user, such as "the kernel has no
/// Landlock ABI 3".</summary>
public sealed record SandboxGap(SandboxCapability Capability, string Reason);

/// <summary>The parts of a policy a sandbox enforces.</summary>
public enum SandboxCapability
{
    /// <summary>Isolation as such: the sandbox cannot confine a process here at all.</summary>
    Isolation,

    /// <summary>Reading only the files and folders the policy names.</summary>
    ReadFiles,

    /// <summary>Writing only the files and folders the policy names.</summary>
    WriteFiles,

    /// <summary>Starting only the processes the policy allows.</summary>
    Processes,

    /// <summary>Keeping the process off the network.</summary>
    Network,

    /// <summary>The memory limit.</summary>
    MemoryLimit,

    /// <summary>The limit on processes.</summary>
    ProcessLimit,

    /// <summary>The time limit.</summary>
    TimeLimit,
}
