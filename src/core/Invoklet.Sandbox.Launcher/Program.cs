using System.Runtime.InteropServices;
using Invoklet.Sandbox.Launcher;
using Invoklet.Sandbox.Launcher.Linux;
using Invoklet.Sandbox.Launcher.MacOS;
using Invoklet.Sandbox.Launching;

// Invoklet.Sandbox.Launcher <policy file> <program> [arguments...]
// Reads and deletes the policy file, confines its own process to it and then becomes <program> with execv, so the
// program and everything it starts stay confined. Both paths must be full paths; the environment passes on unchanged.
// Exit codes: 125 the sandbox could not be set up, 126 wrong arguments, 127 the program could not be started.
if (args.Length < 2 || !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[1]))
{
    Console.Error.WriteLine(
        $"{LauncherProtocol.MessagePrefix}usage: Invoklet.Sandbox.Launcher <full path of the policy file> <full path of the program> [arguments...]");
    return LauncherProtocol.UsageExitCode;
}

try
{
    var policy = PolicyFile.ReadAndDelete(args[0]);
    if (OperatingSystem.IsLinux())
        LinuxConfinement.Apply(policy);
    else if (OperatingSystem.IsMacOS())
        MacConfinement.Apply(policy);
    else
        throw new LauncherException("The sandbox launcher confines a process on Linux and macOS only.");
}
catch (LauncherException exception)
{
    Console.Error.WriteLine(LauncherProtocol.MessagePrefix + exception.Message);
    return LauncherProtocol.SetupFailedExitCode;
}

// Only returns when execv failed.
var errno = Exec.Replace(args[1], args[1..]);
Console.Error.WriteLine(
    $"{LauncherProtocol.MessagePrefix}could not start {args[1]}: {Marshal.GetPInvokeErrorMessage(errno)} (errno {errno}).");
return LauncherProtocol.ExecFailedExitCode;
