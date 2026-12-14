using System.Text.Json;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Launcher;

/// <summary>Reads the policy the host wrote and deletes the file before anything is confined, so it is gone by the time
/// the script runs and never shows in the process list.</summary>
internal static class PolicyFile
{
    public static LauncherPolicy ReadAndDelete(string path)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new LauncherException($"Could not read the policy file {path}: {exception.Message}");
        }
        finally
        {
            TryDelete(path);
        }

        LauncherPolicy? policy;
        try
        {
            policy = JsonSerializer.Deserialize(bytes, LauncherPolicyJson.Default.LauncherPolicy);
        }
        catch (JsonException exception)
        {
            throw new LauncherException($"The policy file is not valid: {exception.Message}");
        }
        if (policy is null)
            throw new LauncherException("The policy file is empty.");
        if (policy.Version != LauncherPolicy.CurrentVersion)
        {
            throw new LauncherException(
                $"The policy file has format version {policy.Version}; this launcher reads version {LauncherPolicy.CurrentVersion}.");
        }
        foreach (var item in policy.Read.Concat(policy.Write).Concat(policy.List).Concat(policy.Execute))
        {
            if (!Path.IsPathFullyQualified(item))
                throw new LauncherException($"The policy file names a path that is not absolute: {item}");
        }
        foreach (var variable in policy.Environment)
        {
            if (variable.IndexOf('=', StringComparison.Ordinal) < 1 || variable.Contains('\0', StringComparison.Ordinal))
                throw new LauncherException($"The policy file has an environment entry that is not NAME=value: {variable}");
        }
        return policy;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Reading already failed or will be reported; a leftover file holds only the policy.
        }
    }
}
