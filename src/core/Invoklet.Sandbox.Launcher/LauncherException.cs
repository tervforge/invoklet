namespace Invoklet.Sandbox.Launcher;

/// <summary>The launcher could not confine the process; the message says why, and nothing is started.</summary>
internal sealed class LauncherException(string message) : Exception(message);
