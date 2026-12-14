using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using Invoklet.Sandbox.Launching;
using Invoklet.Sandbox.Linux;
using Moq;

namespace Invoklet.Sandbox.Tests.Linux;

/// <summary>Two temporary folders, one the tests grant and one they do not, and ways to start the real Linux sandbox
/// and its launcher, also as if the kernel had an older Landlock.</summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxSandboxFixture : IDisposable
{
    public LinuxSandboxFixture()
    {
        Root = Directory.CreateTempSubdirectory("invoklet-sandbox-linux-").FullName;
        Granted = Directory.CreateDirectory(Path.Combine(Root, "granted")).FullName;
        Other = Directory.CreateDirectory(Path.Combine(Root, "other")).FullName;
        GrantedFile = Path.Combine(Granted, "file.txt");
        OtherFile = Path.Combine(Other, "file.txt");
        File.WriteAllText(GrantedFile, "granted");
        File.WriteAllText(OtherFile, "other");
    }

    /// <summary>The launcher the test build publishes beside the module.</summary>
    public static string LauncherPath { get; } = Path.Combine(
        Path.GetDirectoryName(typeof(ISandbox).Assembly.Location)!, LinuxSandbox.LauncherFileName);

    public string Root { get; }

    public string Granted { get; }

    public string Other { get; }

    public string GrantedFile { get; }

    public string OtherFile { get; }

    /// <summary>Whether the tests run as root, for whom Landlock leaves some of other processes' /proc files open.</summary>
    public static bool RunsAsRoot { get; } = File.ReadLines("/proc/self/status")
        .Any(line => line.StartsWith("Uid:", StringComparison.Ordinal) && line.Split('\t', StringSplitOptions.RemoveEmptyEntries)[1] == "0");

    /// <summary>The kernel's own Landlock ABI.</summary>
    public static int KernelAbi { get; } = new LinuxKernel().LandlockAbi();

    /// <summary>The sandbox on this kernel, or on this kernel told it has Landlock <paramref name="abi"/>.</summary>
    public static ISandbox CreateSut(int? abi = null)
    {
        if (abi is null)
            return new LinuxSandbox(new LinuxKernel(), LauncherPath);
        var kernel = new Mock<ILinuxKernel>();
        kernel.SetupGet(item => item.Architecture).Returns(RuntimeInformation.ProcessArchitecture);
        kernel.Setup(item => item.LandlockAbi()).Returns(abi.Value);
        kernel.Setup(item => item.HasSeccompFilter()).Returns(true);
        return new LinuxSandbox(kernel.Object, LauncherPath);
    }

    /// <summary>Writes a policy file for the launcher into the folder the tests own.</summary>
    public string WritePolicy(string content)
    {
        var path = Path.Combine(Root, "policy.json");
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>A launcher policy that lets <paramref name="program"/> run and nothing more.</summary>
    public static string PolicyFor(string program) => JsonSerializer.Serialize(
        LinuxLauncherPolicy.Create(SandboxPolicy.DenyAll, program, Math.Min(KernelAbi, LinuxProbe.NewestKnownAbi),
            LinuxSandbox.FindLoaders()),
        LauncherPolicyJson.Default.LauncherPolicy);

    /// <summary>Runs the launcher itself, without the module, and returns its exit code and standard error.</summary>
    public static async Task<(int ExitCode, string Errors)> RunLauncherAsync(
        CancellationToken cancellationToken, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(LauncherPath) { RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo)!;
        var errors = process.StandardError.ReadToEndAsync(cancellationToken);
        _ = process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return (process.ExitCode, await errors);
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
