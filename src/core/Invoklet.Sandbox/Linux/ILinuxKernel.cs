using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Linux;

/// <summary>What the Linux sandbox asks the kernel before a start; an interface so tests can play older kernels.</summary>
internal interface ILinuxKernel
{
    /// <summary>The architecture of this process.</summary>
    Architecture Architecture { get; }

    /// <summary>The Landlock ABI the kernel offers, or 0 when Landlock is missing or turned off.</summary>
    int LandlockAbi();

    /// <summary>Whether the kernel takes seccomp filters.</summary>
    bool HasSeccompFilter();
}
