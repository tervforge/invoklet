using System.Runtime.InteropServices;
using Invoklet.Sandbox.Launcher;
using Invoklet.Sandbox.Launcher.Linux;
using Invoklet.Sandbox.Launcher.MacOS;
using Invoklet.Sandbox.Launching;

// Invoklet.Sandbox.Launcher <policy file> <program> [arguments...]
// Starts its own copy with --confined as the leader of a new process group and supervises it (see Supervisor): it
// exits with the program's exit code, and kills what the program left running once the program has exited. The copy
// reads and deletes the policy file, keeps only stdin, stdout and stderr open, confines its own process to the policy
// and then becomes <program> with execve, so the program and everything it starts stay confined and in that group.
// Both paths must be full paths. The launcher runs with an empty environment; the program gets the one the policy file
// holds. Exit codes: 125 the sandbox could not be set up, 126 wrong arguments, 127 the program could not be started;
// any other is the program's.
const string ConfinedMode = "--confined";
var confined = args.Length > 0 && args[0] == ConfinedMode;
if (confined)
    args = args[1..];
if (args.Length < 2 || !Path.IsPathFullyQualified(args[0]) || !Path.IsPathFullyQualified(args[1]))
{
    Console.Error.WriteLine(
        $"{LauncherProtocol.MessagePrefix}usage: Invoklet.Sandbox.Launcher <full path of the policy file> <full path of the program> [arguments...]");
    return LauncherProtocol.UsageExitCode;
}

if (!confined)
{
    try
    {
        var self = Environment.ProcessPath ?? throw new LauncherException("The launcher's own path is unknown.");
        return Supervisor.Run(self, [ConfinedMode, .. args]);
    }
    catch (LauncherException exception)
    {
        Console.Error.WriteLine(LauncherProtocol.MessagePrefix + exception.Message);
        return LauncherProtocol.SetupFailedExitCode;
    }
}

LauncherPolicy policy;
try
{
    policy = PolicyFile.ReadAndDelete(args[0]);
    Exec.KeepOnlyStandardStreams();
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
Exec.ResetSignals();
var errno = Exec.Replace(args[1], args[1..], policy.Environment);
Console.Error.WriteLine(
    $"{LauncherProtocol.MessagePrefix}could not start {args[1]}: {Marshal.GetPInvokeErrorMessage(errno)} (errno {errno}).");
return LauncherProtocol.ExecFailedExitCode;
