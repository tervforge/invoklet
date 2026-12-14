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

## Status

The API above is fixed. Linux is built. Windows and macOS come next, each behind `Sandboxes.ForCurrentOs()`; until one
is built for an OS, its `Probe` says so and `Start` refuses. Invoklet does not use the sandbox yet, and its builds do
not ship the launcher.

## Tests

`tests/Invoklet.Sandbox.Tests` holds unit tests for the policy and its paths, and `SandboxContractTests`: one set of
checks every sandbox must pass, run through the rule-breaker app in `tests/fixtures/sandbox/Invoklet.Sandbox.Probe`.
A new sandbox runs the whole set by deriving one class from it; a case whose policy the sandbox cannot enforce on the
machine is skipped. `Linux/` adds what only the Linux sandbox does: the launcher's own checks and the ways around
Landlock that seccomp closes. On Linux the test build publishes the launcher and puts it beside the module.
