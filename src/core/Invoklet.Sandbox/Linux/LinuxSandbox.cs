using System.Runtime.Versioning;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Linux;

/// <summary>
/// The Linux sandbox: starts the program through the launcher, whose confined copy confines its own process with
/// Landlock and seccomp and then becomes the program with execve. The process the caller sees is the outer launcher,
/// which supervises the program's process group and exits with the program's exit code.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxSandbox : SandboxBase
{
    private readonly LinuxProbe probe;
    private readonly string launcherPath;

    public LinuxSandbox()
        : this(new LinuxKernel(), LauncherProcess.DefaultLauncherPath())
    {
    }

    internal LinuxSandbox(ILinuxKernel kernel, string launcherPath)
    {
        probe = new LinuxProbe(kernel, File.Exists);
        this.launcherPath = launcherPath;
    }

    public override string Name => "linux";

    public override bool Isolates => true;

    public override SandboxSupport Probe(SandboxPolicy policy) => probe.Probe(policy, launcherPath);

    protected override ISandboxedProcess StartSupported(SandboxStartInfo startInfo, SandboxPolicy policy)
    {
        var program = LauncherProcess.ResolveProgram(startInfo);
        var launcherPolicy = LinuxLauncherPolicy.ResolveLinks(
            LinuxLauncherPolicy.Create(policy, program, probe.UsableAbi(), FindLoaders()), new FileSystemLinkResolver());
        return LauncherProcess.Start(launcherPath, program, launcherPolicy, startInfo, policy,
            LauncherProcess.MemoryEnvironment(policy));
    }

    /// <summary>The dynamic loaders on this system, which every program needs to run.</summary>
    internal static IEnumerable<string> FindLoaders()
    {
        var loaders = new List<string>();
        foreach (var folder in LinuxBaseProfile.LoaderFolders)
        {
            if (!Directory.Exists(folder))
                continue;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (LinuxBaseProfile.IsLoader(Path.GetFileName(file)))
                    loaders.Add(file);
            }
        }
        return loaders;
    }
}
