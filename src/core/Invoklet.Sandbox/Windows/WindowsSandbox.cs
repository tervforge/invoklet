using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using Invoklet.Sandbox.Launching;
using Microsoft.Win32.SafeHandles;

namespace Invoklet.Sandbox.Windows;

/// <summary>
/// The Windows sandbox. Each run gets an AppContainer profile of its own; the files and folders of the policy are
/// granted to its SID in their access lists; the program is created suspended inside the AppContainer with only its
/// three standard streams inherited, put in a job object, and only then let run. When the run is disposed the job is
/// closed, the grants removed and the profile deleted. No launcher is needed on Windows.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class WindowsSandbox : SandboxBase
{
    /// <summary>The prefix of the AppContainer profiles this sandbox makes.</summary>
    public const string DefaultProfilePrefix = "Invoklet.Sandbox";

    private readonly WindowsProbe probe;
    private readonly string profilePrefix;
    private readonly string journalFolder;

    public WindowsSandbox()
        : this(new WindowsSystem(), DefaultProfilePrefix, GrantJournal.DefaultFolder())
    {
    }

    internal WindowsSandbox(IWindowsSystem system, string profilePrefix, string journalFolder)
    {
        if (AppContainerProfile.NewName(profilePrefix).Length > AppContainerProfile.MaximumNameLength)
            throw new ArgumentException($"The profile prefix \"{profilePrefix}\" is too long for an AppContainer name.", nameof(profilePrefix));
        probe = new WindowsProbe(system);
        this.profilePrefix = profilePrefix;
        this.journalFolder = journalFolder;
    }

    public override string Name => "windows";

    public override bool Isolates => true;

    public override SandboxSupport Probe(SandboxPolicy policy) => probe.Probe(policy);

    /// <summary>Removes what runs that died without cleaning up left behind: their grants, profiles and folders. Only
    /// journals that can be this sandbox's are acted on (see <see cref="IsOwn"/>), so a planted journal cannot make it
    /// delete another folder or profile.</summary>
    public void SweepOrphans() => GrantJournal.Sweep(journalFolder, IsOwn, CleanUp);

    /// <summary>Whether <paramref name="entry"/> is one this sandbox wrote: a profile with its prefix, the SID Windows
    /// derives from that name, and a temporary folder of its own directly in the temporary folder.</summary>
    private bool IsOwn(JournalEntry entry)
    {
        if (!entry.IsOwnedBy(profilePrefix, Path.GetTempPath()))
            return false;
        try
        {
            return AppContainerProfile.SidOf(entry.ProfileName).Value == entry.Sid;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    protected override ISandboxedProcess StartSupported(SandboxStartInfo startInfo, SandboxPolicy policy)
    {
        SweepOrphans();
        var program = ResolveProgram(startInfo);
        var workingDirectory = Path.GetFullPath(startInfo.WorkingDirectory ?? Environment.CurrentDirectory);
        var temporaryFolder = Directory.CreateTempSubdirectory(JournalEntry.TemporaryFolderPrefix).FullName;
        AppContainerProfile? profile = null;
        GrantJournal? journal = null;
        JournalEntry? entry = null;
        try
        {
            // The journal comes first, with the SID the name will get, so a crash at any later point leaves a record.
            var name = AppContainerProfile.NewName(profilePrefix);
            var grants = WindowsGrants.For(policy, program, workingDirectory, temporaryFolder);
            entry = new JournalEntry(name, AppContainerProfile.SidOf(name).Value, temporaryFolder,
                [.. grants.Select(grant => grant.Path)]);
            journal = GrantJournal.Open(journalFolder, entry);
            profile = AppContainerProfile.Create(name);
            foreach (var grant in grants)
                Grant(grant, profile);

            var environment = WindowsEnvironmentBlock.Build(startInfo.Environment,
                LauncherProcess.MemoryEnvironment(policy).Concat(
                [
                    new("TEMP", temporaryFolder),
                    new("TMP", temporaryFolder),
                ]));
            var commandLine = WindowsCommandLine.Build(program, startInfo.ArgumentList);
            var run = new Run(entry, profile, journal);
            var started = Create(program, commandLine, environment, workingDirectory, startInfo, policy, profile,
                run.Finish);
            return started;
        }
        catch
        {
            if (entry is not null && journal is not null)
            {
                new Run(entry, profile, journal).Finish();
            }
            else
            {
                DeleteFolderQuietly(temporaryFolder);
                profile?.Dispose();
            }
            throw;
        }
    }

    /// <summary>What a run leaves to clean up once its processes have gone. If the cleanup fails, the journal is kept
    /// for a later run to finish it.</summary>
    private sealed class Run(JournalEntry entry, AppContainerProfile? profile, GrantJournal journal)
    {
        public void Finish()
        {
            try
            {
                CleanUp(entry);
                journal.Dispose();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                                  or PrivilegeNotHeldException)
            {
                journal.Abandon();
            }
            finally
            {
                profile?.Dispose();
            }
        }
    }

    private static void Grant(WindowsGrant grant, AppContainerProfile profile)
    {
        try
        {
            WindowsAcl.Grant(grant, profile.Sid);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException
                                              or PrivilegeNotHeldException)
        {
            throw new SandboxUnsupportedException("windows", SandboxSupport.Unsupported(new SandboxGap(
                grant.Access == WindowsAccess.Modify ? SandboxCapability.WriteFiles : SandboxCapability.ReadFiles,
                $"Windows did not let the sandbox give its AppContainer access to {grant.Path}: {exception.Message}")));
        }
    }

    private static ISandboxedProcess Create(
        string program, string commandLine, string environment, string workingDirectory, SandboxStartInfo startInfo,
        SandboxPolicy policy, AppContainerProfile profile, Action cleanUp)
    {
        // Never inheritable in the host: CreateSuspended hands the child's ends over through a placeholder process, so
        // a process the host starts at any time cannot inherit them and keep the run's pipes open.
        var input = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.None);
        var output = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
        var error = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
        var limits = WindowsJobLimits.For(policy);
        JobObject? job = null;
        var information = default(NativeMethods.ProcessInformation);
        try
        {
            job = JobObject.Create(limits);
            information = CreateSuspended(program, commandLine, environment, workingDirectory, policy,
                profile, limits, input, output, error);
            input.DisposeLocalCopyOfClientHandle();
            output.DisposeLocalCopyOfClientHandle();
            error.DisposeLocalCopyOfClientHandle();
            job.Assign(information.Process);
            if (NativeMethods.ResumeThread(information.Thread) == uint.MaxValue)
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not start the sandboxed process.");
            NativeMethods.CloseHandle(information.Thread);
            information.Thread = 0;

            var process = new SafeProcessHandle(information.Process, ownsHandle: true);
            return new WindowsSandboxedProcess(process, information.ProcessId, job, input, output, error, startInfo,
                policy.TimeLimit, cleanUp);
        }
        catch
        {
            // Nothing may stay behind suspended: the process is killed before its handles are closed.
            if (information.Process != 0)
            {
                NativeMethods.TerminateProcess(information.Process, WindowsSandboxedProcess.KilledExitCode);
                NativeMethods.CloseHandle(information.Process);
            }
            if (information.Thread != 0)
                NativeMethods.CloseHandle(information.Thread);
            job?.Dispose();
            input.Dispose();
            output.Dispose();
            error.Dispose();
            throw;
        }
    }

    private static NativeMethods.ProcessInformation CreateSuspended(
        string program, string commandLine, string environment, string workingDirectory,
        SandboxPolicy policy, AppContainerProfile profile, WindowsJobLimits limits, AnonymousPipeServerStream input,
        AnonymousPipeServerStream output, AnonymousPipeServerStream error)
    {
        var capabilities = WindowsCapabilities.For(policy);
        var capabilitySids = new nint[capabilities.Count];
        var capabilityList = (NativeMethods.SidAndAttributes*)NativeMemory.AllocZeroed(
            (nuint)Math.Max(1, capabilities.Count), (nuint)sizeof(NativeMethods.SidAndAttributes));
        var securityCapabilities = (NativeMethods.SecurityCapabilities*)NativeMemory.AllocZeroed(
            (nuint)sizeof(NativeMethods.SecurityCapabilities));
        var handles = (nint*)NativeMemory.Alloc(3, (nuint)sizeof(nint));
        var childPolicy = (uint*)NativeMemory.Alloc((nuint)sizeof(uint));
        var packagesPolicy = (uint*)NativeMemory.Alloc((nuint)sizeof(uint));
        var parent = (nint*)NativeMemory.AllocZeroed((nuint)sizeof(nint));
        nint attributeList = 0;
        var placeholder = default(NativeMethods.ProcessInformation);
        try
        {
            for (var i = 0; i < capabilities.Count; i++)
            {
                if (!NativeMethods.ConvertStringSidToSid(capabilities[i], out capabilitySids[i]))
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Windows could not read the capability {capabilities[i]}.");
                capabilityList[i] = new NativeMethods.SidAndAttributes
                {
                    Sid = capabilitySids[i],
                    Attributes = NativeMethods.SeGroupEnabled,
                };
            }
            securityCapabilities->AppContainerSid = profile.NativeSid;
            securityCapabilities->Capabilities = capabilities.Count == 0 ? null : capabilityList;
            securityCapabilities->CapabilityCount = (uint)capabilities.Count;

            placeholder = StartPlaceholder();
            *parent = placeholder.Process;
            handles[0] = CopyInto(placeholder.Process, input.ClientSafePipeHandle);
            handles[1] = CopyInto(placeholder.Process, output.ClientSafePipeHandle);
            handles[2] = CopyInto(placeholder.Process, error.ClientSafePipeHandle);
            *childPolicy = NativeMethods.ProcessCreationChildProcessRestricted;
            *packagesPolicy = NativeMethods.ProcessCreationAllApplicationPackagesOptOut;

            var attributeCount = limits.ChildProcessesBlocked ? 5 : 4;
            nuint size = 0;
            NativeMethods.InitializeProcThreadAttributeList(0, attributeCount, 0, ref size);
            attributeList = (nint)NativeMemory.Alloc(size);
            if (!NativeMethods.InitializeProcThreadAttributeList(attributeList, attributeCount, 0, ref size))
            {
                NativeMemory.Free((void*)attributeList);
                attributeList = 0;
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not prepare the process attributes.");
            }
            Update(attributeList, NativeMethods.ProcThreadAttributeSecurityCapabilities, securityCapabilities,
                (nuint)sizeof(NativeMethods.SecurityCapabilities));
            Update(attributeList, NativeMethods.ProcThreadAttributeParentProcess, parent, (nuint)sizeof(nint));
            // A less privileged AppContainer: what Windows opens to every AppContainer, such as much of the registry,
            // the user's libraries a store app may be given and named objects, stays closed; only what is opened to
            // ALL RESTRICTED APPLICATION PACKAGES, such as the system folders, or granted to this run is reachable.
            Update(attributeList, NativeMethods.ProcThreadAttributeAllApplicationPackagesPolicy, packagesPolicy,
                sizeof(uint));
            // Handle values in the placeholder, which the child inherits as they are; nothing else is inherited.
            Update(attributeList, NativeMethods.ProcThreadAttributeHandleList, handles, (nuint)(3 * sizeof(nint)));
            if (limits.ChildProcessesBlocked)
                Update(attributeList, NativeMethods.ProcThreadAttributeChildProcessPolicy, childPolicy, sizeof(uint));

            var startup = default(NativeMethods.StartupInfoEx);
            startup.StartupInfo.Cb = sizeof(NativeMethods.StartupInfoEx);
            startup.StartupInfo.Flags = NativeMethods.StartfUseStdHandles;
            startup.StartupInfo.StdInput = handles[0];
            startup.StartupInfo.StdOutput = handles[1];
            startup.StartupInfo.StdError = handles[2];
            startup.AttributeList = attributeList;

            // No console at all, whatever CreateNoWindow says. The host's console is a buffer shared with every
            // process attached to it, so a script attached to it could type into it and read the screen. A console of
            // its own needs a conhost.exe, which Windows starts in the process's job; with no processes granted the
            // job holds one process and blocks children, so conhost cannot start. The standard handles are pipes.
            var flags = NativeMethods.ExtendedStartupInfoPresent | NativeMethods.CreateSuspended
                        | NativeMethods.CreateUnicodeEnvironment | NativeMethods.DetachedProcess;

            var line = (commandLine + "\0").ToCharArray();
            var information = default(NativeMethods.ProcessInformation);
            fixed (char* linePointer = line)
            fixed (char* environmentPointer = environment)
            {
                if (!NativeMethods.CreateProcess(program, linePointer, 0, 0, true, flags, environmentPointer,
                        workingDirectory, &startup, &information))
                {
                    var code = Marshal.GetLastPInvokeError();
                    throw new Win32Exception(code, $"Windows could not start {program} in the sandbox: {new Win32Exception(code).Message}");
                }
            }
            return information;
        }
        finally
        {
            // The placeholder's copies of the pipe ends go with it; the child keeps its own.
            if (placeholder.Process != 0)
            {
                NativeMethods.TerminateProcess(placeholder.Process, 0);
                NativeMethods.CloseHandle(placeholder.Process);
            }
            if (placeholder.Thread != 0)
                NativeMethods.CloseHandle(placeholder.Thread);
            NativeMemory.Free(parent);
            if (attributeList != 0)
            {
                NativeMethods.DeleteProcThreadAttributeList(attributeList);
                NativeMemory.Free((void*)attributeList);
            }
            foreach (var sid in capabilitySids)
            {
                if (sid != 0)
                    NativeMethods.LocalFree(sid);
            }
            NativeMemory.Free(capabilityList);
            NativeMemory.Free(securityCapabilities);
            NativeMemory.Free(handles);
            NativeMemory.Free(childPolicy);
            NativeMemory.Free(packagesPolicy);
        }
    }

    /// <summary>
    /// Starts a copy of the host's own program suspended, inheriting nothing. It never runs: it only holds inheritable
    /// copies of the child's pipe ends while the child is created with it as its parent. A handle the host made
    /// inheritable, even for a moment, could be inherited by any process another thread of the host starts then;
    /// inheritable handles that live only in the placeholder cannot.
    /// </summary>
    private static NativeMethods.ProcessInformation StartPlaceholder()
    {
        var image = Environment.ProcessPath ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var line = ("\"" + image + "\"\0").ToCharArray();
        var startup = default(NativeMethods.StartupInfoEx);
        startup.StartupInfo.Cb = sizeof(NativeMethods.StartupInfo);
        var flags = NativeMethods.CreateSuspended | NativeMethods.DetachedProcess;
        var information = default(NativeMethods.ProcessInformation);
        fixed (char* linePointer = line)
        {
            if (!NativeMethods.CreateProcess(image, linePointer, 0, 0, false, flags, null, null, &startup, &information))
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not prepare the sandboxed process's pipes.");
        }
        return information;
    }

    /// <summary>Copies <paramref name="handle"/> into <paramref name="process"/> as an inheritable handle there and
    /// returns its value in that process.</summary>
    private static nint CopyInto(nint process, SafeHandle handle)
    {
        if (!NativeMethods.DuplicateHandle(NativeMethods.CurrentProcess, handle.DangerousGetHandle(), process,
                out var copy, 0, inheritHandle: true, NativeMethods.DuplicateSameAccess))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not hand the pipes to the sandboxed process.");
        }
        return copy;
    }

    private static void Update(nint list, nuint attribute, void* value, nuint size)
    {
        if (!NativeMethods.UpdateProcThreadAttribute(list, 0, attribute, value, size, 0, 0))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"Windows could not set the process attribute 0x{attribute:X}.");
    }

    /// <summary>The program as a full path: as given when it is one, otherwise found on the PATH the process gets,
    /// trying the extensions of PATHEXT when the name has none.</summary>
    /// <summary>
    /// The full path of the program to start. A batch file is refused: CreateProcess hands it to cmd.exe, which reads
    /// the whole command line again with its own rules, so an argument the caller meant as text could run commands.
    /// </summary>
    internal static string ResolveProgram(SandboxStartInfo startInfo)
    {
        var program = FindProgram(startInfo);
        var extension = Path.GetExtension(program);
        if (extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase))
        {
            throw new SandboxPolicyException(
                $"The sandbox does not start batch files ({program}): cmd.exe would read their arguments as commands. "
                + "Start cmd.exe /c with the arguments quoted for cmd.exe, if that is what is meant.");
        }
        return program;
    }

    private static string FindProgram(SandboxStartInfo startInfo)
    {
        var name = startInfo.FileName;
        if (Path.IsPathFullyQualified(name))
            return name;
        if (name.IndexOfAny(['\\', '/']) >= 0)
            return Path.GetFullPath(name, startInfo.WorkingDirectory ?? Environment.CurrentDirectory);

        var extensions = Path.HasExtension(name)
            ? [string.Empty]
            : (Value(startInfo, "PATHEXT") ?? ".COM;.EXE;.BAT;.CMD")
                .Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var folder in (Value(startInfo, "PATH") ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(folder.Trim('"'), name + extension);
                if (Path.IsPathFullyQualified(candidate) && File.Exists(candidate))
                    return candidate;
            }
        }
        throw new FileNotFoundException($"{name} was not found on the PATH.", name);
    }

    private static string? Value(SandboxStartInfo startInfo, string name) =>
        startInfo.Environment.TryGetValue(name, out var value) ? value : null;

    private static void CleanUp(JournalEntry entry)
    {
        var sid = new System.Security.Principal.SecurityIdentifier(entry.Sid);
        foreach (var path in entry.Paths)
            WindowsAcl.Revoke(path, sid);
        AppContainerProfile.Delete(entry.ProfileName);
        // Throws when the folder stays, so the journal is kept and a later sweep tries again.
        if (Directory.Exists(entry.TemporaryFolder))
            Directory.Delete(entry.TemporaryFolder, recursive: true);
    }

    private static void DeleteFolderQuietly(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
