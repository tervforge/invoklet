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

## Status

The API above is fixed. The operating-system sandboxes come next, each behind `Sandboxes.ForCurrentOs()`; until one is
built for an OS, its `Probe` says so and `Start` refuses. `Invoklet.Sandbox.Launcher` is the native launcher of the
Linux and macOS sandboxes; for now it only replaces itself with the program it is given.

## Tests

`tests/Invoklet.Sandbox.Tests` holds unit tests for the policy and its paths, and `SandboxContractTests`: one set of
checks every sandbox must pass, run through the rule-breaker app in `tests/fixtures/sandbox/Invoklet.Sandbox.Probe`.
A new sandbox runs the whole set by deriving one class from it.
