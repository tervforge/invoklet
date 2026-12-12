using System.Diagnostics;

namespace Invoklet.Sandbox;

/// <summary>
/// The run without a sandbox: starts the process as <see cref="Process"/> does and ignores the policy, so every grant
/// counts as given and no limit applies. This is the path a caller takes while the sandbox is off.
/// </summary>
internal sealed class NoSandbox : SandboxBase
{
    public override string Name => "none";

    public override bool Isolates => false;

    public override SandboxSupport Probe(SandboxPolicy policy) => SandboxSupport.Supported;

    protected override ISandboxedProcess StartSupported(SandboxStartInfo startInfo, SandboxPolicy policy)
    {
        var process = new Process { StartInfo = ToProcessStartInfo(startInfo) };
        try
        {
            process.Start();
        }
        catch
        {
            process.Dispose();
            throw;
        }
        return new ProcessSandboxedProcess(process);
    }

    internal static ProcessStartInfo ToProcessStartInfo(SandboxStartInfo startInfo)
    {
        var processStartInfo = new ProcessStartInfo(startInfo.FileName)
        {
            UseShellExecute = false,
            CreateNoWindow = startInfo.CreateNoWindow,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = startInfo.StandardInputEncoding,
            StandardOutputEncoding = startInfo.StandardOutputEncoding,
            StandardErrorEncoding = startInfo.StandardErrorEncoding,
        };
        if (startInfo.WorkingDirectory is { } workingDirectory)
            processStartInfo.WorkingDirectory = workingDirectory;
        foreach (var argument in startInfo.ArgumentList)
            processStartInfo.ArgumentList.Add(argument);
        processStartInfo.Environment.Clear();
        foreach (var (name, value) in startInfo.Environment)
        {
            if (value is not null)
                processStartInfo.Environment[name] = value;
        }
        return processStartInfo;
    }
}
