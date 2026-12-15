using System.Collections;
using System.Text;

namespace Invoklet.Sandbox;

/// <summary>What to start in a sandbox. Standard input, output and error are always redirected, and the program is
/// never started through the shell.</summary>
public sealed class SandboxStartInfo
{
    /// <summary>What a program needs to find its way: the search path, the user's folders, the language and time zone,
    /// the temporary folder, where .NET is installed and, on Windows, where the system is. Nothing that holds a secret.</summary>
    private static readonly string[] BaseVariables =
    [
        "PATH", "HOME", "USER", "LOGNAME", "SHELL", "LANG", "LANGUAGE", "TZ", "TMPDIR", "TERM", "DOTNET_ROOT",
        "PATHEXT", "SystemRoot", "SystemDrive", "windir", "ComSpec", "TEMP", "TMP", "USERPROFILE", "USERNAME",
        "HOMEDRIVE", "HOMEPATH", "APPDATA", "LOCALAPPDATA", "ProgramData", "ProgramFiles", "ProgramFiles(x86)",
        "ProgramW6432", "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432", "NUMBER_OF_PROCESSORS",
        "PROCESSOR_ARCHITECTURE", "PROCESSOR_IDENTIFIER", "OS",
    ];

    /// <summary>Starts <paramref name="fileName"/> with only the basic variables of the current process
    /// (<c>PATH</c>, <c>HOME</c>, the locale, the temporary folder, where .NET and Windows are), so tokens and keys in the
    /// host's environment do not reach a script unless the caller passes them: set them in <see cref="Environment"/>, or
    /// call <see cref="PassHostEnvironment()"/>.</summary>
    public SandboxStartInfo(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        FileName = fileName;
        Environment = new Dictionary<string, string?>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (DictionaryEntry variable in System.Environment.GetEnvironmentVariables())
        {
            var name = (string)variable.Key;
            if (IsBase(name))
                Environment[name] = (string?)variable.Value;
        }
    }

    /// <summary>The program to start.</summary>
    public string FileName { get; }

    /// <summary>The program's arguments, each passed as it is, without shell quoting.</summary>
    public IList<string> ArgumentList { get; } = [];

    /// <summary>The working folder, or null for the current one.</summary>
    public string? WorkingDirectory { get; set; }

    /// <summary>The process's environment: the basic variables at first. A null value leaves the variable out.</summary>
    public IDictionary<string, string?> Environment { get; }

    /// <summary>Passes every variable of the current process, as a script run without a sandbox would get them;
    /// variables already set here keep their values.</summary>
    public SandboxStartInfo PassHostEnvironment()
    {
        foreach (DictionaryEntry variable in System.Environment.GetEnvironmentVariables())
            Environment.TryAdd((string)variable.Key, (string?)variable.Value);
        return this;
    }

    /// <summary>Passes the named variables of the current process, those it has; variables already set here keep their
    /// values.</summary>
    public SandboxStartInfo PassHostEnvironment(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        foreach (var name in names)
        {
            if (System.Environment.GetEnvironmentVariable(name) is { } value)
                Environment.TryAdd(name, value);
        }
        return this;
    }

    private static bool IsBase(string name)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return name.StartsWith("LC_", comparison) || name.StartsWith("DOTNET_ROOT_", comparison)
               || BaseVariables.Any(item => string.Equals(item, name, comparison));
    }

    /// <summary>The encoding of stdin, or null for the platform's default.</summary>
    public Encoding? StandardInputEncoding { get; set; }

    /// <summary>The encoding of stdout, or null for the platform's default.</summary>
    public Encoding? StandardOutputEncoding { get; set; }

    /// <summary>The encoding of stderr, or null for the platform's default.</summary>
    public Encoding? StandardErrorEncoding { get; set; }

    /// <summary>Whether to start the process without a console window (Windows only). The Windows sandbox always starts
    /// it without a console, whatever this says, so that a script cannot use the host's.</summary>
    public bool CreateNoWindow { get; set; } = true;
}
