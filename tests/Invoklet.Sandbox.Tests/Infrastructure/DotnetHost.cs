using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Tests.Infrastructure;

/// <summary>The dotnet host that runs these tests, and the folder it lives in, for starting the probe the same way.</summary>
internal static class DotnetHost
{
    /// <summary>The dotnet installation root: the runtime folder is <c>&lt;root&gt;/shared/Microsoft.NETCore.App/&lt;version&gt;</c>.</summary>
    public static string Root { get; } =
        Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));

    /// <summary>The full path of the dotnet executable.</summary>
    public static string Executable { get; } = FindHost();

    private static string FindHost()
    {
        var beside = Path.Combine(Root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        if (File.Exists(beside))
            return beside;
        return Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } fromSdk && File.Exists(fromSdk)
            ? fromSdk
            : throw new InvalidOperationException($"No dotnet host found beside the runtime in {Root}.");
    }
}
