using System.Text.Json.Serialization;

namespace Invoklet.Sandbox.Launching;

/// <summary>
/// What the host hands the launcher: the policy already turned into paths and switches, so the launcher only applies
/// it. Written by the Invoklet.Sandbox module as JSON to a file only the user can read; the launcher reads it, deletes
/// it and then confines itself. The same source file is compiled into both projects, so the two always agree.
/// </summary>
internal sealed class LauncherPolicy
{
    /// <summary>The only format version this launcher understands; it refuses any other.</summary>
    public const int CurrentVersion = 2;

    /// <summary>The format version.</summary>
    [JsonPropertyName("v")]
    public int Version { get; set; }

    /// <summary>The Landlock ABI to use, which the host probed. The launcher refuses when the kernel has less.</summary>
    [JsonPropertyName("landlockAbi")]
    public int LandlockAbi { get; set; }

    /// <summary>Files and folders the process may read.</summary>
    [JsonPropertyName("read")]
    public string[] Read { get; set; } = [];

    /// <summary>Files and folders the process may read and change.</summary>
    [JsonPropertyName("write")]
    public string[] Write { get; set; } = [];

    /// <summary>Folders whose names alone the process may list, not what is under them. macOS only: getcwd opens the
    /// working folder there, so the working folder is listed here.</summary>
    [JsonPropertyName("list")]
    public string[] List { get; set; } = [];

    /// <summary>Files the process may run, and folders under which it may run anything.</summary>
    [JsonPropertyName("execute")]
    public string[] Execute { get; set; } = [];

    /// <summary>Whether the process may start other processes.</summary>
    [JsonPropertyName("processes")]
    public bool Processes { get; set; }

    /// <summary>Whether the process may open network sockets.</summary>
    [JsonPropertyName("network")]
    public bool Network { get; set; }

    /// <summary>The program's environment, as NAME=value entries. The launcher itself starts with an empty environment,
    /// so nothing the script's environment sets (LD_PRELOAD, DYLD_*, DOTNET_*) acts on the launcher before it is
    /// confined; it hands these to the program only when it becomes it with execve.</summary>
    [JsonPropertyName("environment")]
    public string[] Environment { get; set; } = [];

    /// <summary>The limit on the process's private writable memory (RLIMIT_DATA), or null for none.</summary>
    [JsonPropertyName("dataLimitBytes")]
    public long? DataLimitBytes { get; set; }
}

/// <summary>The exit codes and message prefix the launcher and the host share.</summary>
internal static class LauncherProtocol
{
    /// <summary>The launcher could not confine the process; nothing was started. Stderr has one line saying why.</summary>
    public const int SetupFailedExitCode = 125;

    /// <summary>The launcher was called with wrong arguments.</summary>
    public const int UsageExitCode = 126;

    /// <summary>The confined program could not be started.</summary>
    public const int ExecFailedExitCode = 127;

    /// <summary>Starts every line the launcher writes to stderr.</summary>
    public const string MessagePrefix = "invoklet-sandbox: ";
}

[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(LauncherPolicy))]
internal sealed partial class LauncherPolicyJson : JsonSerializerContext;
