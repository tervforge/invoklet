using Invoklet.Sandbox.Probe;

namespace Invoklet.Sandbox.Tests.Infrastructure;

/// <summary>What one run of the probe printed and returned.</summary>
internal sealed record ProbeResult(int ExitCode, string Output)
{
    public bool Worked => ExitCode == 0 && Output.StartsWith(ProbeProtocol.Ok, StringComparison.Ordinal);

    public bool WasDenied => ExitCode == ProbeProtocol.DeniedExitCode
                             && Output.StartsWith(ProbeProtocol.Denied, StringComparison.Ordinal);
}

/// <summary>Starts the rule-breaker probe in a sandbox through the dotnet host and collects its answer.</summary>
internal static class ProbeRunner
{
    /// <summary>The probe's assembly, built beside the tests.</summary>
    public static string ProbeAssembly { get; } = typeof(ProbeProtocol).Assembly.Location;

    /// <summary>The folders the probe must read to run at all: the dotnet installation and its own folder.</summary>
    public static SandboxPolicyBuilder MinimalPolicy() => new SandboxPolicyBuilder()
        .AllowRead(DotnetHost.Root)
        .AllowRead(Path.GetDirectoryName(ProbeAssembly)!);

    public static SandboxStartInfo StartInfo(string workingDirectory, params string[] command)
    {
        var startInfo = new SandboxStartInfo(DotnetHost.Executable) { WorkingDirectory = workingDirectory };
        startInfo.ArgumentList.Add(ProbeAssembly);
        foreach (var part in command)
            startInfo.ArgumentList.Add(part);
        return startInfo;
    }

    public static async Task<ProbeResult> RunAsync(
        ISandbox sandbox, SandboxPolicy policy, SandboxStartInfo startInfo, CancellationToken cancellationToken)
    {
        await using var process = sandbox.Start(startInfo, policy);
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errors = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new ProbeResult(process.ExitCode, (await output).Trim() + (await errors).Trim());
    }

    public static Task<ProbeResult> RunAsync(
        ISandbox sandbox, SandboxPolicy policy, string workingDirectory, CancellationToken cancellationToken,
        params string[] command) =>
        RunAsync(sandbox, policy, StartInfo(workingDirectory, command), cancellationToken);
}
