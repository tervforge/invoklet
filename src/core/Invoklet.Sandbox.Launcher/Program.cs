using System.Runtime.InteropServices;
using Invoklet.Sandbox.Launcher;

// invoklet-sandbox-launcher <program> [arguments...]
// Replaces itself with <program>, which must be a full path; the environment passes on unchanged.
if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
{
    Console.Error.WriteLine("The sandbox launcher runs on Linux and macOS only.");
    return Exec.UsageExitCode;
}
if (args.Length == 0 || !Path.IsPathFullyQualified(args[0]))
{
    Console.Error.WriteLine("Usage: Invoklet.Sandbox.Launcher <full path of the program> [arguments...]");
    return Exec.UsageExitCode;
}

// Only returns when execv failed.
var errno = Exec.Replace(args[0], args);
Console.Error.WriteLine($"Could not start {args[0]}: {Marshal.GetPInvokeErrorMessage(errno)} (errno {errno}).");
return Exec.FailedExitCode;
