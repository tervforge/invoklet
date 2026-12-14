using System.Runtime.InteropServices;
using Invoklet.Sandbox.Launcher;
using Invoklet.Sandbox.Launcher.Linux;
using Invoklet.Sandbox.Launcher.MacOS;
using Invoklet.Sandbox.Launching;

// Invoklet.Sandbox.Launcher <policy file> <program> [arguments...]
// Reads and deletes the policy file, starts a process group of its own, confines its own process to the policy and then
// becomes <program> with execve, so the program and everything it starts stay confined and in that group. Both paths
// must be full paths. The launcher runs with an empty environment; the program gets the one the policy file holds.
// Exit codes: 125 the sandbox could not be set up, 126 wrong arguments, 127 the program could not be started.
if (args.Length < 2 || !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[1]))
{
    Console.Error.WriteLine(
        $"{LauncherProtocol.MessagePrefix}usage: Invoklet.Sandbox.Launcher <full path of the policy file> <full path of the program> [arguments...]");
    return LauncherProtocol.UsageExitCode;
}

LauncherPolicy policy;
try
{
    policy = PolicyFile.ReadAndDelete(args[0]);
    Exec.StartProcessGroup();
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

// Only returns when execve failed.
var errno = Exec.Replace(args[1], args[1..], policy.Environment);
Console.Error.WriteLine(
    $"{LauncherProtocol.MessagePrefix}could not start {args[1]}: {Marshal.GetPInvokeErrorMessage(errno)} (errno {errno}).");
return LauncherProtocol.ExecFailedExitCode;
