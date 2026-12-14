using System.Diagnostics;
using System.Text.Json;
using Invoklet.Sandbox.Launching;
using Invoklet.Sandbox.Linux;
using Invoklet.Sandbox.MacOS;

namespace Invoklet.Sandbox.Tests.Launcher;

/// <summary>A temporary folder for policy files, and a way to run the launcher itself, without the module.</summary>
internal sealed class LauncherFixture : IDisposable
{
    /// <summary>The launcher the test build publishes beside the module on Linux and macOS.</summary>
    public static string LauncherPath { get; } = Path.Combine(
        Path.GetDirectoryName(typeof(ISandbox).Assembly.Location)!, LauncherProcess.LauncherFileName);

    public LauncherFixture()
    {
        Root = new DirectoryInfo(Directory.CreateTempSubdirectory("invoklet-sandbox-launcher-").FullName).FullName;
    }

    public string Root { get; }

    /// <summary>A program every Linux and macOS system has.</summary>
    public static string TrueProgram => File.Exists("/usr/bin/true") ? "/usr/bin/true" : "/bin/true";

    /// <summary>Writes a policy file for the launcher into the folder the tests own.</summary>
    public string WritePolicy(string content)
    {
        var path = Path.Combine(Root, "policy.json");
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>A launcher policy for this system that lets <paramref name="program"/> run and nothing more.</summary>
    public static string PolicyFor(string program)
    {
        LauncherPolicy policy;
        if (OperatingSystem.IsMacOS())
        {
            policy = MacLauncherPolicy.Create(SandboxPolicy.DenyAll, program);
        }
        else if (OperatingSystem.IsLinux())
        {
            policy = LinuxLauncherPolicy.Create(SandboxPolicy.DenyAll, program,
                Math.Min(new LinuxKernel().LandlockAbi(), LinuxProbe.NewestKnownAbi), LinuxSandbox.FindLoaders());
        }
        else
        {
            throw new PlatformNotSupportedException("The launcher runs on Linux and macOS only.");
        }
        return JsonSerializer.Serialize(policy, LauncherPolicyJson.Default.LauncherPolicy);
    }

    /// <summary>Runs the launcher and returns its exit code and standard error.</summary>
    public static async Task<(int ExitCode, string Errors)> RunLauncherAsync(
        CancellationToken cancellationToken, params string[] arguments)
    {
        var (exitCode, _, errors) = await RunLauncherWithOutputAsync(cancellationToken, arguments);
        return (exitCode, errors);
    }

    /// <summary>Runs the launcher and returns its exit code, standard output and standard error.</summary>
    public static async Task<(int ExitCode, string Output, string Errors)> RunLauncherWithOutputAsync(
        CancellationToken cancellationToken, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(LauncherPath) { RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo)!;
        var errors = process.StandardError.ReadToEndAsync(cancellationToken);
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return (process.ExitCode, await output, await errors);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
