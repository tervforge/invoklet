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
| Time limit | `LimitTime(time)` | no limit |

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
- `Start` probes first. When any grant or limit cannot be enforced here it starts nothing and throws
  `SandboxUnsupportedException`, whose `Support.Gaps` say what and why. A process never runs with weaker protection
  than the policy asks for.

`ISandboxedProcess` has the same surface as Invoklet's `IChildProcess` (text and raw streams, `Id`, `Kill` of the
whole tree, `WaitForExitAsync`, `ExitCode`), so the launch of a script can switch to it without changing its callers.

## Linux

The Linux sandbox starts `Invoklet.Sandbox.Launcher`, a small NativeAOT program that must sit beside
`Invoklet.Sandbox.dll`. The module writes the policy, already turned into paths and switches, to a file only the user
can read; the launcher reads and deletes it, confines its own process and then becomes the program with `execv`. So the
process the caller gets is the program itself, and everything it starts is confined the same way. If the launcher
cannot apply the policy, nothing of the program runs: it exits with `Sandboxes.SetupFailedExitCode` (125) and one line
on standard error that starts with `invoklet-sandbox:`.

It needs Linux 5.13 or newer with Landlock turned on, seccomp filters, and an x64 or arm64 machine. `Probe` names
whichever is missing. Only x64 has been run so far; the arm64 system call numbers are from the kernel's tables.

| Grant | How it is enforced |
| --- | --- |
| Read, write | Landlock rules on the granted paths. Writing covers creating, deleting, renaming and truncating. |
| Run programs | Landlock's execute right on the program, the listed programs (or, for any process, everything it may read) and the dynamic loader; seccomp refuses `fork`, `vfork` and `clone` of a new process when no program is granted. Threads always work. |
| Network | Without the grant seccomp refuses every socket. With it, TCP and UDP work, while Unix sockets stay refused, so the process cannot reach local services such as the Docker socket. |
| Memory | Exact for .NET programs: the managed heap gets `DOTNET_GCHeapHardLimit`. Approximate for everything: `RLIMIT_DATA` is the limit plus 256 MB for the runtime's own memory. |
| Time | The host kills the process tree when the time is up. |
| Process count | Not enforceable yet: it needs cgroups. With programs granted, a process limit is a gap and `Start` refuses. |

Every confined process may also read what a program needs to start, and no user data: the shared library folders,
time zones, `/dev/urandom`, `/proc`, the cgroup limits and the processor list (and, with the network, the resolver
files and trusted certificates). It may write `/dev/null`. The full list, with a reason per line, is in
`Linux/LinuxBaseProfile.cs`. Seccomp also refuses, whatever the policy: `ptrace` and reading other processes' memory,
`mount` and new namespaces, `bpf`, kernel keys, `io_uring`, kernel modules, `userfaultfd`, the x32 system calls and
system calls of another architecture.

What depends on the kernel and the user:

- Landlock ABI 1 (Linux 5.13 to 5.18) cannot rename or link a file into another folder, even a writable one.
- Before ABI 3 (Linux 6.2) Landlock cannot tell truncating apart, so seccomp refuses `truncate` everywhere.
- From ABI 6 (Linux 6.12) Landlock keeps the process from signalling processes outside the sandbox. Before that,
  seccomp lets a process with no programs granted signal only itself, but a process that may start programs can still
  signal other processes of the same user.
- `/proc` is readable as a whole, because a child's `/proc/self` is a different folder from its parent's. Landlock
  keeps the private files of processes outside the sandbox (`environ`, `maps`, `mem`, open files) closed, but only for
  a normal user: run as root, the process can read other processes' `environ` and `maps`. Run scripts as a normal user.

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
| Read, write | Seatbelt rules on the granted paths, matched by their real path (`/private/var`, not `/var`). |
| Run programs | `process-exec` on the program and the listed programs (or, for any process, `/bin`, `/usr/bin`, `/usr/libexec` and everything it may read); `process-fork` only when programs are granted. |
| Network | Without the grant no socket can be made. With it, IP connections in and out work, and of the Unix sockets only mDNSResponder, which answers name lookups. |
| Memory | Only the managed heap of .NET programs, through `DOTNET_GCHeapHardLimit`: macOS does not enforce `RLIMIT_DATA`, so other programs have no memory limit. |
| Time | The host kills the process tree when the time is up. |
| Process count | Not enforceable: macOS counts processes per user, not per sandbox. With programs granted, a process limit is a gap and `Start` refuses. |

Every confined process may also read the system's libraries and frameworks, the dyld cache, ICU data, time zones and
`/dev/urandom`, ask a few system daemons (user names, notifications, logging; with the network, name lookup and
certificate trust), read kernel settings, list the names in the root folder `/` (dyld opens it to start any program)
and in its working folder (getcwd opens it), and see that any file exists and its size (`file-read-metadata`), but not
what is in it. It may signal and inspect only itself, or with programs granted, the processes of its own sandbox.

## Status

The API above is fixed. Linux and macOS are built. Windows comes next, behind `Sandboxes.ForCurrentOs()`; until it is
built there, its `Probe` says so and `Start` refuses. Invoklet does not use the sandbox yet, and its builds do not
ship the launcher.

## Tests

`tests/Invoklet.Sandbox.Tests` holds unit tests for the policy and its paths, and `SandboxContractTests`: one set of
checks every sandbox must pass, run through the rule-breaker app in `tests/fixtures/sandbox/Invoklet.Sandbox.Probe`.
A new sandbox runs the whole set by deriving one class from it; a case whose policy the sandbox cannot enforce on the
machine is skipped. `Launcher/` checks the launcher itself, and `Unix/ConfinementTests` the ways out of a folder or a
process that the Linux and macOS sandboxes both close; `Linux/` and `MacOS/` add what only one of them needs. On
Linux and macOS the test build publishes the launcher and puts it beside the module.
