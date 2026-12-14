using System.Runtime.Versioning;
using System.Text.Json;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Linux;

/// <summary>
/// The Linux sandbox: starts the program through the launcher, which confines its own process with Landlock and
/// seccomp and then becomes the program with execv. The process the caller sees is the program itself, with the
/// launcher's process id.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxSandbox : SandboxBase
{
    /// <summary>The launcher's file name; it is looked for beside this assembly.</summary>
    public const string LauncherFileName = "Invoklet.Sandbox.Launcher";

    private readonly LinuxProbe probe;
    private readonly string launcherPath;

    public LinuxSandbox()
        : this(new LinuxKernel(), DefaultLauncherPath())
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
        var program = ResolveProgram(startInfo);
        var launcherPolicy = LinuxLauncherPolicy.Create(policy, program, probe.UsableAbi(), FindLoaders());

        // The policy goes through a file only the user can read, in a folder of its own; the launcher deletes the file
        // before it confines itself, and the folder goes when the process is disposed.
        var folder = Directory.CreateTempSubdirectory("invoklet-sandbox-").FullName;
        try
        {
            var policyFile = Path.Combine(folder, "policy.json");
            using (var stream = new FileStream(policyFile, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            }))
            {
                JsonSerializer.Serialize(stream, launcherPolicy, LauncherPolicyJson.Default.LauncherPolicy);
            }

            var processStartInfo = NoSandbox.ToProcessStartInfo(startInfo);
            processStartInfo.FileName = launcherPath;
            processStartInfo.ArgumentList.Insert(0, policyFile);
            processStartInfo.ArgumentList.Insert(1, program);
            foreach (var (name, value) in LinuxLauncherPolicy.MemoryEnvironment(policy))
                processStartInfo.Environment[name] = value;

            var process = new System.Diagnostics.Process { StartInfo = processStartInfo };
            try
            {
                process.Start();
            }
            catch
            {
                process.Dispose();
                throw;
            }
            return new ProcessSandboxedProcess(process, policy.TimeLimit, () => DeleteFolder(folder));
        }
        catch
        {
            DeleteFolder(folder);
            throw;
        }
    }

    private static string DefaultLauncherPath() =>
        Path.Combine(Path.GetDirectoryName(typeof(LinuxSandbox).Assembly.Location) ?? AppContext.BaseDirectory,
            LauncherFileName);

    /// <summary>The program as a full path: as given when it is one, otherwise found on the PATH the process gets.</summary>
    private static string ResolveProgram(SandboxStartInfo startInfo)
    {
        if (Path.IsPathFullyQualified(startInfo.FileName))
            return startInfo.FileName;
        if (startInfo.FileName.Contains('/', StringComparison.Ordinal))
            return Path.GetFullPath(startInfo.FileName, startInfo.WorkingDirectory ?? Environment.CurrentDirectory);
        var path = startInfo.Environment.TryGetValue("PATH", out var value) ? value : null;
        foreach (var folder in (path ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(folder, startInfo.FileName);
            if (Path.IsPathFullyQualified(candidate) && File.Exists(candidate))
                return candidate;
        }
        throw new FileNotFoundException($"{startInfo.FileName} was not found on the PATH.", startInfo.FileName);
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

    private static void DeleteFolder(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
