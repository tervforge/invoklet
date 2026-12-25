using Invoklet.Sandbox.Linux;
using Moq;

namespace Invoklet.Sandbox.Tests.Linux;

/// <summary>A kernel that has everything the Linux sandbox needs, and a launcher that exists, until a test takes
/// something away.</summary>
internal sealed class LinuxProbeFixture
{
    public const string LauncherPath = "/opt/invoklet/Invoklet.Sandbox.Launcher";

    public Mock<ILinuxKernel> Kernel { get; } = new();

    public bool LauncherExists { get; set; } = true;

    public LinuxProbeFixture()
    {
        Kernel.SetupGet(kernel => kernel.Architecture).Returns(System.Runtime.InteropServices.Architecture.X64);
        Kernel.Setup(kernel => kernel.LandlockAbi()).Returns(6);
        Kernel.Setup(kernel => kernel.HasSeccompFilter()).Returns(true);
    }

    public LinuxProbe CreateSut() => new(Kernel.Object, path => LauncherExists && path == LauncherPath);

    public static SandboxPolicy Policy(
        ProcessAccess processAccess = ProcessAccess.None, int? processLimit = null, long? memoryLimit = null,
        NetworkAccess network = NetworkAccess.None, string[]? read = null, string[]? write = null,
        string[]? programs = null) =>
        new(read ?? [], write ?? [], processAccess, programs ?? [], network, memoryLimit, processLimit, null);
}
