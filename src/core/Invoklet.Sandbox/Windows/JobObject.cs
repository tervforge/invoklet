using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Invoklet.Sandbox.Windows;

/// <summary>
/// The job object a sandboxed process runs in: closing it kills every process in it, an unhandled exception ends a
/// process instead of showing a dialog, the limits of the policy apply to the whole tree, and no process in it can use
/// the clipboard, other processes' windows, global atoms or system settings.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class JobObject : IDisposable
{
    private readonly Handle handle;

    private JobObject(Handle handle)
    {
        this.handle = handle;
    }

    public static JobObject Create(WindowsJobLimits limits)
    {
        var raw = NativeMethods.CreateJobObject(0, 0);
        if (raw == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not create the sandbox's job object.");
        var job = new JobObject(new Handle(raw));
        try
        {
            job.Apply(limits);
            return job;
        }
        catch
        {
            job.Dispose();
            throw;
        }
    }

    public void Assign(nint process)
    {
        if (!Enter(out var job))
            throw new ObjectDisposedException(nameof(JobObject));
        try
        {
            if (!NativeMethods.AssignProcessToJobObject(job, process))
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not put the process in the sandbox's job object.");
        }
        finally
        {
            handle.DangerousRelease();
        }
    }

    /// <summary>How many processes of the job still run; 0 once the job is closed or cannot be read.</summary>
    public uint ActiveProcesses()
    {
        if (!Enter(out var job))
            return 0;
        try
        {
            var info = default(NativeMethods.JobBasicAccountingInformation);
            return NativeMethods.QueryInformationJobObject(job, NativeMethods.JobObjectBasicAccountingInformation,
                &info, (uint)sizeof(NativeMethods.JobBasicAccountingInformation), null)
                ? info.ActiveProcesses
                : 0;
        }
        finally
        {
            handle.DangerousRelease();
        }
    }

    /// <summary>Kills every process in the job. Does nothing once they have all gone or the job is closed.</summary>
    public void Terminate(uint exitCode)
    {
        if (!Enter(out var job))
            return;
        try
        {
            _ = NativeMethods.TerminateJobObject(job, exitCode);
        }
        finally
        {
            handle.DangerousRelease();
        }
    }

    public void Dispose() => handle.Dispose();

    /// <summary>
    /// Takes a reference to the handle, so a Dispose on another thread cannot close it, and Windows cannot give its
    /// number to another object, before the caller's DangerousRelease. False once the job is closed.
    /// </summary>
    private bool Enter(out nint job)
    {
        job = 0;
        var added = false;
        try
        {
            handle.DangerousAddRef(ref added);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        job = handle.DangerousGetHandle();
        return added;
    }

    private void Apply(WindowsJobLimits limits)
    {
        var info = new NativeMethods.JobExtendedLimitInformation();
        info.BasicLimitInformation.LimitFlags =
            NativeMethods.JobObjectLimitKillOnJobClose | NativeMethods.JobObjectLimitDieOnUnhandledException;
        if (limits.ActiveProcessLimit is { } processes)
        {
            info.BasicLimitInformation.LimitFlags |= NativeMethods.JobObjectLimitActiveProcess;
            info.BasicLimitInformation.ActiveProcessLimit = (uint)processes;
        }
        if (limits.JobMemoryLimitBytes is { } memory)
        {
            info.BasicLimitInformation.LimitFlags |= NativeMethods.JobObjectLimitJobMemory;
            info.JobMemoryLimit = (nuint)memory;
        }
        var raw = handle.DangerousGetHandle();
        if (!NativeMethods.SetInformationJobObject(raw, NativeMethods.JobObjectExtendedLimitInformation, &info,
                (uint)sizeof(NativeMethods.JobExtendedLimitInformation)))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not set the limits of the sandbox's job object.");
        }

        var restrictions = NativeMethods.JobObjectUiLimitAll;
        if (!NativeMethods.SetInformationJobObject(raw, NativeMethods.JobObjectBasicUiRestrictions, &restrictions,
                sizeof(uint)))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not set the interface limits of the sandbox's job object.");
        }
    }

    private sealed class Handle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public Handle(nint raw)
            : base(ownsHandle: true)
        {
            SetHandle(raw);
        }

        protected override bool ReleaseHandle() => NativeMethods.CloseHandle(handle);
    }
}
