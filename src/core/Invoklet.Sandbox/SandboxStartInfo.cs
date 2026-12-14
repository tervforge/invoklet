using System.Collections;
using System.Text;

namespace Invoklet.Sandbox;

/// <summary>What to start in a sandbox. Standard input, output and error are always redirected, and the program is
/// never started through the shell.</summary>
public sealed class SandboxStartInfo
{
    /// <summary>Starts <paramref name="fileName"/>, with the environment of the current process as a copy the caller can
    /// change.</summary>
    public SandboxStartInfo(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        FileName = fileName;
        Environment = new Dictionary<string, string?>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (DictionaryEntry variable in System.Environment.GetEnvironmentVariables())
            Environment[(string)variable.Key] = (string?)variable.Value;
    }

    /// <summary>The program to start.</summary>
    public string FileName { get; }

    /// <summary>The program's arguments, each passed as it is, without shell quoting.</summary>
    public IList<string> ArgumentList { get; } = [];

    /// <summary>The working folder, or null for the current one.</summary>
    public string? WorkingDirectory { get; set; }

    /// <summary>The process's environment. A null value leaves the variable out.</summary>
    public IDictionary<string, string?> Environment { get; }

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
