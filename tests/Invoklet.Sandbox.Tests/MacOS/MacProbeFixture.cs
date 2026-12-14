using Invoklet.Sandbox.MacOS;
using Moq;

namespace Invoklet.Sandbox.Tests.MacOS;

/// <summary>A macOS that has everything the sandbox needs, and a launcher that exists, until a test takes something
/// away.</summary>
internal sealed class MacProbeFixture
{
    public const string LauncherPath = "/Applications/Invoklet.app/Contents/MacOS/Invoklet.Sandbox.Launcher";

    public Mock<IMacSystem> System { get; } = new();

    public bool LauncherExists { get; set; } = true;

    public MacProbeFixture()
    {
        System.SetupGet(system => system.Architecture).Returns(global::System.Runtime.InteropServices.Architecture.Arm64);
        System.Setup(system => system.HasSandboxInit()).Returns(true);
    }

    public MacProbe CreateSut() => new(System.Object, path => LauncherExists && path == LauncherPath);
}
