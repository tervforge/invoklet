# Invoklet.Sandbox

Runs a child process with or without operating-system isolation, through one API. The module stands alone: it
references no other Invoklet project and no package, so another program can use it as it is.

The sandbox is off unless the caller turns it on. With it off, a process starts exactly as `Process.Start` would
start it.

## Policy

A `SandboxPolicy` lists what the process may do. Everything else is denied.

| Grant | Builder call | Default |
| --- | --- | --- |
| Read files and folders | `AllowRead(path)` | none |
| Read and write files and folders | `AllowWrite(path)` | none |
| Start other programs | `AllowProgram(path)`, `AllowAnyProcess()` | none |
| Network, loopback included | `AllowNetwork()` | none |
| Memory limit | `LimitMemory(bytes)` | no limit |
| Process limit | `LimitProcesses(count)` | no limit |
| Time limit, at most just under 50 days | `LimitTime(time)` | no limit |

Paths are normalized as they are added: they must be absolute, `..` is collapsed, links are resolved where they
exist (on macOS `/var` becomes `/private/var`), and the Windows `\\?\` prefix is dropped. An empty path, a relative
path or a root throws `SandboxPolicyException` with a message that names it. Macros such as `$(CurrentQueryPath)`
are the caller's to expand first.

## Starting a process

```csharp
var policy = new SandboxPolicyBuilder()
    .AllowRead(runtimeFolder)
    .AllowRead(scriptBinFolder)
    .AllowWrite(scriptOutputFolder)
    .LimitMemory(512L * 1024 * 1024)
    .Build();

ISandbox sandbox = sandboxOn ? Sandboxes.ForCurrentOs() : Sandboxes.None;

var support = sandbox.Probe(policy);       // what this OS can enforce, and why not where it cannot
var startInfo = new SandboxStartInfo(dotnetPath) { WorkingDirectory = outputFolder };
startInfo.ArgumentList.Add(scriptAssembly);
await using var process = sandbox.Start(startInfo, policy);   // stdin, stdout and stderr are redirected
```

- `Sandboxes.None` starts the process as it is and ignores the policy. `Isolates` is false.
- `Sandboxes.ForCurrentOs()` is the operating system's own isolation: AppContainer and a job object on Windows,
  `sandbox_init` from the launcher on macOS, Landlock and seccomp from the launcher on Linux. No other program is
  installed or started for it.
- The program gets a small environment by default: `PATH`, `HOME`, the user and language variables, `TMPDIR`, the
  dotnet root and, on Windows, the system folders and profile variables. Tokens and keys in the host's environment
  stay out. `startInfo.PassHostEnvironment("NAME")` passes chosen variables on, `PassHostEnvironment()` all of them.
- `Start` probes first. When any grant or limit cannot be enforced here it starts nothing and throws
  `SandboxUnsupportedException`, whose `Support.Gaps` say what and why. A process never runs with weaker protection
  than the policy asks for.

`ISandboxedProcess` has the same surface as Invoklet's `IChildProcess` (text and raw streams, `Id`, `Kill` of the
whole tree, `WaitForExitAsync`, `ExitCode`), so the launch of a script can switch to it without changing its callers.

## Linux

The Linux sandbox starts `Invoklet.Sandbox.Launcher`, a small NativeAOT program that must sit beside
`Invoklet.Sandbox.dll`. The module hands the policy, already turned into paths and switches, to the launcher on its
standard input: its length on one line, then the policy itself. No file is written, so no other process of the user
can read or swap it. The launcher starts a copy of itself as the leader of a new process group and stays its parent.
The copy reads exactly that many bytes of standard input and leaves the rest to the program, marks every inherited
file descriptor but stdin, stdout and stderr close-on-exec,
confines its own process and then becomes the program with `execve`, so everything the program starts is confined the
same way. The process the caller gets is the outer launcher: it exits with the program's exit code (or 128 plus the
signal that ended it), and when the program exits it kills whatever the program left running. So on Linux and macOS
a run ends with its program, while on Windows what the program left running stops on dispose. The module gives the
launcher its own process id, and the launcher waits on that process's exit with a pidfd (macOS: kqueue), falling back
to checking four times a second that its parent is still that process: when the host dies, even by `SIGKILL`, the
launcher kills the run. The launcher itself starts with an empty environment, so
nothing the script's environment sets (`LD_PRELOAD`, `DYLD_*`, `DOTNET_*`) acts on it before the policy is applied;
the program's environment travels in the policy and the launcher hands it over with `execve`. If the launcher
cannot apply the policy, nothing of the program runs: it exits with `Sandboxes.SetupFailedExitCode` (125) and one line
on standard error that starts with `invoklet-sandbox:`. A program that did run can exit with 125 and write the same
line, so a caller must never take 125 as a reason to run the program again without the sandbox.

It needs Linux 5.13 or newer with Landlock turned on, seccomp filters, and an x64 or arm64 machine. `Probe` names
whichever is missing. Only x64 has been run so far; the arm64 system call numbers are from the kernel's tables.

| Grant | How it is enforced |
| --- | --- |
| Read, write | Landlock rules on the granted paths. Writing covers creating, deleting, renaming and truncating. The module resolves symbolic links in the granted paths when the run starts, and the launcher opens each path without following any link: if a link has appeared in a granted path since, `Start` fails instead of granting where the link points. A link is followed only in a folder that only root can change, such as `/usr`; a link in a folder the user can write, where a run could have put it, makes `Start` fail and the caller gives the real path. Creating symbolic links is refused. |
| Run programs | None or any. With any, Landlock's execute right on everything the process may read; seccomp refuses `fork`, `vfork` and `clone` of a new process when no program is granted. Threads always work. A list of programs is a gap and `Start` refuses: Landlock has to let the process run the dynamic loader, and the loader runs any file the process may read. |
| Network | Without the grant seccomp refuses every socket. With it, TCP and UDP work, while Unix sockets stay refused, so the process cannot reach local services such as the Docker socket. `socketpair` always makes only stream and seqpacket pairs, which .NET uses inside one process; datagram pairs are refused. |
| Memory | Not enforceable yet: it needs cgroups. `RLIMIT_DATA` would not count shared memory (`MAP_SHARED`, `memfd_create`, `/dev/shm`), which the .NET runtime itself needs, and holds per process, so a memory limit is a gap and `Start` refuses. |
| Time | When the time is up, the run is disposed or the host dies, the launcher kills the program's whole process group, which also reaches children whose parent has gone, and the program by its own id as well. The launcher keeps the program's exited process unreaped until that kill is done, so the group id cannot have gone to another group. Seccomp refuses `setpgid` and `setsid`, so no process of the run can leave the group. |
| Process count | Not enforceable yet: it needs cgroups. With programs granted, a process limit is a gap and `Start` refuses. |

Every confined process may also read what a program needs to start, and no user data: the shared library folders,
time zones, `/dev/urandom`, `/proc`, the cgroup limits and the processor list (and, with the network, the resolver
files and trusted certificates). It may write `/dev/null`. The full list, with a reason per line, is in
`Linux/LinuxBaseProfile.cs`. Seccomp also refuses, whatever the policy: `ptrace` and reading other processes' memory,
`mount` and new namespaces, `bpf`, kernel keys, `io_uring`, kernel modules, `userfaultfd`, the x32 system calls and
system calls of another architecture, System V shared memory, semaphores and message queues, what only root may do
(`reboot`, `kexec_*`, setting the clock, `swapon`, `iopl`, `syslog`, `acct`, setting the host name, `quotactl`),
watching files (`inotify_add_watch`, `fanotify_*`; `FileSystemWatcher` does not
work in the sandbox), and changing the limits, scheduling, priority or I/O priority of another process (`prlimit64`,
`sched_set*`, `setpriority`, `ioprio_set` on anything but the caller itself; a thread of the caller other than the one
calling counts as another process, so per-thread affinity is refused). It refuses changing a file's mode, owner, times or extended attributes (`chmod`,
`chown`, `utimensat`, `setxattr` and their other forms) on every file, the writable folders included, because Landlock
does not cover them and could otherwise not stop them on a file the process may only read. `File.Copy` still works: it
ignores the refused mode, as it does on file systems that keep no modes. Before anything else the launcher drops
every capability, the bounding and ambient sets included, so a run started as root has none of root's powers.

What depends on the kernel and the user:

- Landlock ABI 1 (Linux 5.13 to 5.18) cannot rename or link a file into another folder, even a writable one.
- Before ABI 3 (Linux 6.2) Landlock cannot tell truncating apart, so seccomp refuses `truncate` everywhere.
- From ABI 6 (Linux 6.12) Landlock keeps the process from signalling processes outside the sandbox. Before that,
  seccomp lets a process with no programs granted signal only itself, and refuses making another process the owner
  of a file's signals (`F_SETOWN`, `FIOSETOWN`), but a process that may start programs could
  signal other processes of the same user, the host included, so with programs granted `Start` refuses.
- `/proc` is readable as a whole, because a child's `/proc/self` is a different folder from its parent's. Landlock
  keeps the private files of processes outside the sandbox (`environ`, `maps`, `mem`, open files) closed. Run as root
  this holds too, because the launcher drops root's capabilities first; still, run scripts as a normal user.

Gap reasons and launcher messages are in English.

## macOS

The macOS sandbox uses the same launcher. Before it becomes the program, the launcher applies a Seatbelt profile to
its own process with `sandbox_init_with_parameters`, the call `sandbox-exec` and Chromium use; no other program is
started for it. The profile denies everything by default; every rule in it has a comment in
`Invoklet.Sandbox.Launcher/MacOS/SeatbeltProfile.cs`. Paths go into the profile as parameters, never as text, so a
quote or a bracket in a path cannot change it. `Probe` reports an architecture other than arm64 and x64, a macOS
without `sandbox_init_with_parameters`, and a missing launcher.

| Grant | How it is enforced |
| --- | --- |
| Read, write | Seatbelt rules on the granted paths, matched by their real path (`/private/var`, not `/var`). As on Linux, links are followed only in folders only root can change, and creating symbolic links is refused. |
| Run programs | `process-exec` on the program and the listed programs (or, for any process, `/bin`, `/usr/bin`, `/usr/libexec` and everything it may read); `process-fork` only when programs are granted. |
| Network | Without the grant no socket can be made. With it, IP connections in and out work, and of the Unix sockets only mDNSResponder, which answers name lookups. |
| Memory | Not enforceable: macOS does not enforce `RLIMIT_DATA`, and capping only the .NET heap would leave native memory and child processes unlimited, so a memory limit is a gap and `Start` refuses. |
| Time | As on Linux: the launcher kills the program's whole process group, and the program by its own id, when the time is up, the run is disposed, the host dies or the program exits. Seatbelt cannot stop a process from leaving the group with `setsid`, so with programs granted a time limit is a gap and `Start` refuses; without programs the program is the only process and is always stopped. |
| Process count | Not enforceable: macOS counts processes per user, not per sandbox. With programs granted, a process limit is a gap and `Start` refuses. |

Every confined process may also read the system's libraries and frameworks, the dyld cache, ICU data, time zones and
`/dev/urandom`, ask a few system daemons (user names, notifications, logging; with the network, name lookup and
certificate trust), read kernel settings except the process table (`kern.proc`), list the names in the root folder `/` (dyld opens it to start any program)
and in its working folder (getcwd opens it), and see that any file exists and its size (`file-read-metadata`), but not
what is in it. It may signal and inspect only itself, or with programs granted, the processes of its own sandbox.

## Windows

Windows needs no launcher: the module itself creates the process, through kernel32, userenv and advapi32. Each run
gets an AppContainer profile of its own, and runs as a less privileged AppContainer, outside `ALL APPLICATION
PACKAGES`: what Windows opens to every store app, such as much of the registry, stays closed, and the process gets the
registryRead capability for the keys every program reads, named `Invoklet.Sandbox.` and a random number, so two scripts running at
once never share a grant. The files and folders of the policy are granted to that profile's SID in their access
lists, the program is created suspended inside the AppContainer with only its three standard streams inherited, put
in a job object, and only then let run. The three pipe ends are never inheritable in the host: they are copied into a
suspended placeholder process that never runs, the program is created with the placeholder as its parent and inherits
them from there, and the placeholder is then ended. So no process the host starts, from any thread, can get them and
keep a run's output open. When the run is disposed the job is closed, which
kills every process in it; once the job's last process has gone (dispose waits up to 10 seconds for it), the grants are
removed and the profile is deleted, on a thread of its own so dispose does not hold up the thread pool. Edits of
access lists are taken one at a time across the user's session, and a run waits at most 30 seconds for another's
edit: past that its start fails, or its cleanup is left to the next sweep. Creating a profile and changing the access list of a folder the
user owns needs no administrator rights. `Probe` reports a Windows older than 10 1809 (build 17763) and a Windows
without `CreateAppContainerProfile`.

| Grant | How it is enforced |
| --- | --- |
| Read, write | Allow entries for the profile's SID on the granted paths, inherited by everything under a folder. A granted folder or file itself may be written but not deleted or renamed, so a run cannot swap it for a link. A folder every less privileged AppContainer may already read (`ALL RESTRICTED APPLICATION PACKAGES`), such as Program Files or the Windows folder, is left as it is. The working folder and the folders above a grant get an entry that lets the process pass through them, not read them; it is written on the folder alone, so Windows does not rewrite everything under it. |
| Run programs | Batch files are refused, because cmd.exe would read their arguments as commands. None: the job allows one process and the process is created with the policy that stops it creating children. Any: whatever the process may read. A list of programs is not enforceable: Windows allows either none or any, so it is a gap and `Start` refuses. |
| Network | Without the grant the AppContainer has no network capability and no connection works, loopback included. With it, the internetClient, internetClientServer and privateNetworkClientServer capabilities: the internet and the local network in both directions, but still not loopback, which only an administrator can open to an AppContainer. |
| Memory | The job's memory limit, at the policy's limit plus 256 MB for the runtime itself, over every process of the job; the managed heap of .NET programs gets the policy's limit exactly through `DOTNET_GCHeapHardLimit`. |
| Time | The host kills the job when the time is up. |
| Process count | The job's limit on active processes. A console program that starts without a console of its own gets a conhost.exe in the job, which counts too. |

The job also kills a process on an unhandled exception instead of showing a dialog, and keeps every process in it off
the clipboard, other processes' windows and handles, global atoms, system settings, desktops and logging off. `TEMP`
and `TMP` point to a folder of the run's own, which it may write and which is deleted after it.

The process always starts with no console at all, only the pipes of its standard handles, whatever
`CreateNoWindow` says. Attached to the host's console it could type into it and read its screen, and a console of its
own needs a conhost.exe in the job, which a run with no processes granted cannot start.

Before the profile is created and any grant is made, the run writes the profile's name, its SID and every path it may
grant to a journal under `%LOCALAPPDATA%\Invoklet.Sandbox\runs`, and holds the file open until it has cleaned up. If
the host dies first, or the profile or the run's folder could not be deleted, the next start of the sandbox finds the journal no
process holds, removes the grants, deletes the profile and the run's folder, and then the journal. It acts only on a
journal named for its profile whose profile has the sandbox's prefix, whose SID is the one Windows derives from that
name, and whose folder is an `invoklet-sandbox-` folder directly in the temporary folder; any other is left alone.

Removing the grants removes the entries for the run's SID and nothing else. A file the script created in a writable
folder keeps the access list it was created with: the folder's inherited entries, which go with the grant, plus any
the script managed to set itself, for example one that lets every AppContainer (`ALL APPLICATION PACKAGES`) read or change it.
Such a file stays open to other AppContainers after the run, so a caller should treat what a script wrote as
untrusted and not grant the same folder to other sandboxed runs.

Granting a large folder writes an entry on every file under it, which takes a while for a big tree, so a caller should
grant the folders a script needs, such as the exact package folders it uses, and not a whole package cache.

## Status

The API above is fixed. Linux, macOS and Windows are built. Invoklet does not use the sandbox yet, and its builds do
not ship the launcher.

## Tests

`tests/Invoklet.Sandbox.Tests` holds unit tests for the policy and its paths, and `SandboxContractTests`: one set of
checks every sandbox must pass, run through the rule-breaker app in `tests/fixtures/sandbox/Invoklet.Sandbox.Probe`.
A new sandbox runs the whole set by deriving one class from it; a case whose policy the sandbox cannot enforce on the
machine is skipped. `Launcher/` checks the launcher itself, and `Confinement/ConfinementTests` the ways out of a folder
or a process that every sandbox closes; `Linux/`, `MacOS/` and `Windows/` add what only one of them needs. On Linux and
macOS the test build publishes the launcher and puts it beside the module.
