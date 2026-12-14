using System.Runtime.Versioning;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.MacOS;

/// <summary>
/// The macOS sandbox: starts the program through the launcher, which applies a Seatbelt profile to its own process with
/// <c>sandbox_init_with_parameters</c> and then becomes the program with execv. The process the caller sees is the
/// program itself, with the launcher's process id.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed class MacSandbox : SandboxBase
{
    private readonly MacProbe probe;
    private readonly string launcherPath;

    public MacSandbox()
        : this(new MacSystem(), LauncherProcess.DefaultLauncherPath())
    {
    }

    internal MacSandbox(IMacSystem system, string launcherPath)
    {
        probe = new MacProbe(system, File.Exists);
        this.launcherPath = launcherPath;
    }

    public override string Name => "macos";

    public override bool Isolates => true;

    public override SandboxSupport Probe(SandboxPolicy policy) => probe.Probe(policy, launcherPath);

    protected override ISandboxedProcess StartSupported(SandboxStartInfo startInfo, SandboxPolicy policy)
    {
        // Seatbelt checks the real path of what runs, so a program reached through a link is granted where it lives.
        var resolver = new FileSystemLinkResolver();
        var program = resolver.Resolve(LauncherProcess.ResolveProgram(startInfo));
        var workingFolder = resolver.Resolve(Path.GetFullPath(startInfo.WorkingDirectory ?? Environment.CurrentDirectory));
        var launcherPolicy = MacLauncherPolicy.Create(policy, program, workingFolder);
        return LauncherProcess.Start(launcherPath, program, launcherPolicy, startInfo, policy,
            LauncherProcess.MemoryEnvironment(policy));
    }
}
