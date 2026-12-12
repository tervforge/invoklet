namespace Invoklet.Sandbox;

/// <summary>The sandboxes a caller chooses from.</summary>
public static class Sandboxes
{
    /// <summary>No sandbox: the process starts as it always has, and the policy is ignored. The default while the user
    /// has not turned the sandbox on.</summary>
    public static ISandbox None { get; } = new NoSandbox();

    /// <summary>The operating system's own isolation: AppContainer and a job object on Windows, <c>sandbox_init</c> on
    /// macOS, Landlock and seccomp on Linux. Where it is not available its <see cref="ISandbox.Probe"/> says why, and
    /// <see cref="ISandbox.Start"/> refuses to run anything.</summary>
    public static ISandbox ForCurrentOs() => new UnavailableSandbox(
        $"The sandbox for {OperatingSystemName()} is not built yet.");

    private static string OperatingSystemName() =>
        OperatingSystem.IsWindows() ? "Windows"
        : OperatingSystem.IsMacOS() ? "macOS"
        : OperatingSystem.IsLinux() ? "Linux"
        : "this operating system";
}
