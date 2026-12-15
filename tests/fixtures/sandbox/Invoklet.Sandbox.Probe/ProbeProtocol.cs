namespace Invoklet.Sandbox.Probe;

/// <summary>The probe's commands and answers, shared with the tests that start it.</summary>
public static class ProbeProtocol
{
    /// <summary><c>read &lt;path&gt;</c>: reads the file.</summary>
    public const string Read = "read";

    /// <summary><c>write &lt;path&gt;</c>: creates or overwrites the file.</summary>
    public const string Write = "write";

    /// <summary><c>exec &lt;program&gt; [arguments]</c>: starts the program and waits for it.</summary>
    public const string Exec = "exec";

    /// <summary><c>connect &lt;host&gt; &lt;port&gt;</c>: opens a TCP connection.</summary>
    public const string Connect = "connect";

    /// <summary><c>alloc &lt;megabytes&gt;</c>: allocates and touches that much memory.</summary>
    public const string Alloc = "alloc";

    /// <summary><c>spawn &lt;count&gt;</c>: starts that many copies of itself at once, then stops them. A bounded stand-in
    /// for a fork bomb, so a run without a sandbox cannot take the machine down.</summary>
    public const string Spawn = "spawn";

    /// <summary><c>wait</c>: waits until its stdin closes; the copies <see cref="Spawn"/> starts run it.</summary>
    public const string Wait = "wait";

    /// <summary><c>getenv &lt;name&gt;</c>: prints the variable, or <see cref="Unset"/>.</summary>
    public const string GetEnv = "getenv";

    /// <summary><c>cwd</c>: prints the working folder.</summary>
    public const string Cwd = "cwd";

    /// <summary><c>rename &lt;from&gt; &lt;to&gt;</c>: moves a file.</summary>
    public const string Rename = "rename";

    /// <summary><c>truncate &lt;path&gt;</c>: cuts a file to nothing by its path, with the truncate system call (Linux).</summary>
    public const string Truncate = "truncate";

    /// <summary><c>chmod &lt;path&gt;</c>: lets everyone write the file, by its path (Linux and macOS).</summary>
    public const string ChangeMode = "chmod";

    /// <summary><c>touch &lt;path&gt;</c>: sets the file's last write time to 2000-01-01, by its path.</summary>
    public const string Touch = "touch";

    /// <summary><c>copy &lt;from&gt; &lt;to&gt;</c>: copies a file with File.Copy, which also copies its mode.</summary>
    public const string Copy = "copy";

    /// <summary><c>signal &lt;pid&gt;</c>: sends SIGCONT, which changes nothing for a running process, to another process
    /// (Linux and macOS).</summary>
    public const string Signal = "signal";

    /// <summary><c>threads</c>: runs work on many threads at once with Parallel.For.</summary>
    public const string Threads = "threads";

    /// <summary><c>x32</c>: makes a system call in the x32 ABI's numbers (Linux on x64).</summary>
    public const string X32 = "x32";

    /// <summary><c>sleep</c>: waits for ever, reading nothing, so only a kill ends it.</summary>
    public const string Sleep = "sleep";

    /// <summary><c>orphan</c>: starts a copy of itself that runs <see cref="Sleep"/>, prints the copy's process id on a
    /// line of its own and exits, leaving the copy running without its parent.</summary>
    public const string Orphan = "orphan";

    /// <summary><c>setsid</c>: tries to leave its process group by starting a session of its own (Linux and macOS).</summary>
    public const string SetSid = "setsid";

    /// <summary><c>limits &lt;pid&gt;</c>: reads the open-file limit of a process with prlimit64, 0 being itself (Linux).</summary>
    public const string Limits = "limits";

    /// <summary><c>dgram-pair</c>: makes a connected pair of Unix datagram sockets (Linux).</summary>
    public const string DatagramPair = "dgram-pair";

    /// <summary><c>stream-pair</c>: makes a connected pair of Unix stream sockets (Linux).</summary>
    public const string StreamPair = "stream-pair";

    /// <summary><c>watch &lt;path&gt;</c>: watches a file or folder for changes with inotify (Linux).</summary>
    public const string Watch = "watch";

    /// <summary><c>shm</c>: makes a System V shared memory segment (Linux).</summary>
    public const string SharedMemory = "shm";

    /// <summary><c>set-owner &lt;pid|self&gt;</c>: names a process as the owner of a pipe with fcntl F_SETOWN, which
    /// would send it SIGIO (Linux).</summary>
    public const string SetOwner = "set-owner";

    /// <summary>Printed by <see cref="GetEnv"/> for a variable that is not set.</summary>
    public const string Unset = "<unset>";

    /// <summary>Printed, with exit code 0, when the action worked.</summary>
    public const string Ok = "OK";

    /// <summary>Printed first, with exit code <see cref="DeniedExitCode"/>, when the operating system refused it.</summary>
    public const string Denied = "DENIED";

    /// <summary>Printed first, with exit code <see cref="ErrorExitCode"/>, when it failed for another reason.</summary>
    public const string Error = "ERROR";

    /// <summary>The exit code of a refusal.</summary>
    public const int DeniedExitCode = 13;

    /// <summary>The exit code of any other failure, a wrong command included.</summary>
    public const int ErrorExitCode = 2;
}
