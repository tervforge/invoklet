using Invoklet.Sandbox.Linux;
using Invoklet.Sandbox.MacOS;
using Invoklet.Sandbox.Windows;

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
    public static ISandbox ForCurrentOs()
    {
        if (OperatingSystem.IsLinux())
            return new LinuxSandbox();
        if (OperatingSystem.IsMacOS())
            return new MacSandbox();
        if (OperatingSystem.IsWindows())
            return new WindowsSandbox();
        return new UnavailableSandbox($"The sandbox for {OperatingSystemName()} is not built yet.");
    }

    /// <summary>The exit code of a sandboxed process whose sandbox could not be set up after it started, as when the
    /// launcher found the system unable to apply the policy. Nothing of the program ran; standard error has one
    /// line, starting with <c>invoklet-sandbox:</c>, that says why. A program that did run can exit with the same code
    /// and write the same line, so take it as a reason to show, never as proof the program did not run: in particular,
    /// never run the program again without the sandbox because of it.</summary>
    public const int SetupFailedExitCode = Launching.LauncherProtocol.SetupFailedExitCode;

    private static string OperatingSystemName() =>
        OperatingSystem.IsWindows() ? "Windows"
        : OperatingSystem.IsMacOS() ? "macOS"
        : OperatingSystem.IsLinux() ? "Linux"
        : "this operating system";
}
