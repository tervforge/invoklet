using System.Text.Json;

namespace Invoklet.Sandbox.Launching;

/// <summary>
/// Starts a program through the native launcher of the Linux and macOS sandboxes: starts the launcher with the host's
/// process id, the program and an empty environment, and writes the launcher policy, with the program's environment,
/// first on the launcher's standard input. The policy never touches the disk, so no other process can read or swap it.
/// </summary>
internal static class LauncherProcess
{
    /// <summary>The launcher's file name; the sandboxes look for it beside this assembly.</summary>
    public const string LauncherFileName = "Invoklet.Sandbox.Launcher";

    /// <summary>Where the launcher is looked for: beside Invoklet.Sandbox.dll.</summary>
    public static string DefaultLauncherPath() =>
        Path.Combine(Path.GetDirectoryName(typeof(LauncherProcess).Assembly.Location) ?? AppContext.BaseDirectory,
            LauncherFileName);

    public static ISandboxedProcess Start(
        string launcherPath, string program, LauncherPolicy launcherPolicy, SandboxStartInfo startInfo,
        SandboxPolicy policy, IEnumerable<KeyValuePair<string, string>> environment)
    {
        var processStartInfo = CreateStartInfo(launcherPath, program, launcherPolicy, startInfo, environment);
        var message = Message(launcherPolicy);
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
        try
        {
            try
            {
                var input = process.StandardInput.BaseStream;
                input.Write(message);
                input.Flush();
            }
            catch (IOException)
            {
                // The launcher exited before it read the policy, so it runs nothing; its exit code and its line on
                // stderr say why.
            }
            return new ProcessSandboxedProcess(process, policy.TimeLimit, launcher: true);
        }
        catch
        {
            // Nothing may run on unwatched.
            process.Kill(entireProcessTree: true);
            process.Dispose();
            throw;
        }
    }

    /// <summary>What the launcher reads first on standard input: the policy's length in decimal digits, a newline and
    /// the policy as JSON.</summary>
    internal static byte[] Message(LauncherPolicy launcherPolicy)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(launcherPolicy, LauncherPolicyJson.Default.LauncherPolicy);
        var header = System.Text.Encoding.ASCII.GetBytes(
            json.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n");
        return [.. header, .. json];
    }

    /// <summary>How the launcher itself is started: with the host's process id and the program as its arguments and an
    /// empty environment. The program's environment, <paramref name="startInfo"/>'s with <paramref name="environment"/> on top,
    /// goes into <paramref name="launcherPolicy"/>, and the launcher hands it on only after it has confined itself.</summary>
    internal static System.Diagnostics.ProcessStartInfo CreateStartInfo(
        string launcherPath, string program, LauncherPolicy launcherPolicy, SandboxStartInfo startInfo,
        IEnumerable<KeyValuePair<string, string>> environment)
    {
        var processStartInfo = NoSandbox.ToProcessStartInfo(startInfo);
        processStartInfo.FileName = launcherPath;
        processStartInfo.ArgumentList.Insert(0, "--host");
        processStartInfo.ArgumentList.Insert(1, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        processStartInfo.ArgumentList.Insert(2, program);
        foreach (var (name, value) in environment)
            processStartInfo.Environment[name] = value;
        launcherPolicy.Environment = [.. processStartInfo.Environment
            .Where(variable => variable.Value is not null)
            .Select(variable => $"{variable.Key}={variable.Value}")];
        processStartInfo.Environment.Clear();
        return processStartInfo;
    }

    /// <summary>The program as a full path: as given when it is one, otherwise found on the PATH the process gets.</summary>
    public static string ResolveProgram(SandboxStartInfo startInfo)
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

    /// <summary>The environment variables that set the managed heap limit, in the hexadecimal the runtime reads: on
    /// Linux the exact part of the memory limit, beside RLIMIT_DATA.</summary>
    public static IEnumerable<KeyValuePair<string, string>> MemoryEnvironment(SandboxPolicy policy)
    {
        if (policy.MemoryLimitBytes is { } limit)
            yield return new("DOTNET_GCHeapHardLimit", limit.ToString("X", System.Globalization.CultureInfo.InvariantCulture));
    }
}
