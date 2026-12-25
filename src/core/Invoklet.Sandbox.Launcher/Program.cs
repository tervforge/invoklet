using System.Globalization;
using System.Runtime.InteropServices;
using Invoklet.Sandbox.Launcher;
using Invoklet.Sandbox.Launcher.Linux;
using Invoklet.Sandbox.Launcher.MacOS;
using Invoklet.Sandbox.Launching;

// Invoklet.Sandbox.Launcher --host <host pid> <program> [arguments...]
// Starts its own copy with --confined as the leader of a new process group and supervises it (see Supervisor): it
// exits with the program's exit code, and kills what the program left running once the program has exited or the host
// has gone. The copy reads the policy from the start of standard input (see PolicyInput), keeps only stdin, stdout and
// stderr open, confines its own process to the policy and then becomes <program> with execve, so the program and
// everything it starts stay confined and in that group. The program's path must be a full path. The launcher runs with
// an empty environment; the program gets the one the policy holds. Exit codes: 125 the sandbox could not be set up,
// 126 wrong arguments, 127 the program could not be started; any other is the program's.
const string ConfinedMode = "--confined";
const string HostOption = "--host";
var confined = args.Length > 0 && args[0] == ConfinedMode;
var host = 0;
if (confined)
    args = args[1..];
else if (args.Length > 1 && args[0] == HostOption && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out host)
         && host > 0)
    args = args[2..];
else
    args = [];
if (args.Length < 1 || !Path.IsPathFullyQualified(args[0]))
{
    Console.Error.WriteLine(
        $"{LauncherProtocol.MessagePrefix}usage: Invoklet.Sandbox.Launcher --host <host pid> <full path of the program> [arguments...] (the policy comes on standard input)");
    return LauncherProtocol.UsageExitCode;
}

if (!confined)
{
    try
    {
        var self = Environment.ProcessPath ?? throw new LauncherException("The launcher's own path is unknown.");
        return Supervisor.Run(self, host, [ConfinedMode, .. args]);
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
    policy = PolicyInput.Read();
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
var errno = Exec.Replace(args[0], args, policy.Environment);
Console.Error.WriteLine(
    $"{LauncherProtocol.MessagePrefix}could not start {args[0]}: {Marshal.GetPInvokeErrorMessage(errno)} (errno {errno}).");
return LauncherProtocol.ExecFailedExitCode;
