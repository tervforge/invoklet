using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Invoklet.Sandbox.Windows;

/// <summary>
/// The job object a sandboxed process runs in: closing it kills every process in it, an unhandled exception ends a
/// process instead of showing a dialog, the limits of the policy apply to the whole tree, and no process in it can use
/// the clipboard, other processes' windows, global atoms or system settings.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class JobObject : IDisposable
{
    private nint handle;

    private JobObject(nint handle)
    {
        this.handle = handle;
    }

    public static JobObject Create(WindowsJobLimits limits)
    {
        var handle = NativeMethods.CreateJobObject(0, 0);
        if (handle == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not create the sandbox's job object.");
        var job = new JobObject(handle);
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
        if (!NativeMethods.AssignProcessToJobObject(handle, process))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not put the process in the sandbox's job object.");
    }

    /// <summary>How many processes of the job still run; 0 once the job is closed or cannot be read.</summary>
    public uint ActiveProcesses()
    {
        if (handle == 0)
            return 0;
        var info = default(NativeMethods.JobBasicAccountingInformation);
        return NativeMethods.QueryInformationJobObject(handle, NativeMethods.JobObjectBasicAccountingInformation, &info,
            (uint)sizeof(NativeMethods.JobBasicAccountingInformation), null)
            ? info.ActiveProcesses
            : 0;
    }

    /// <summary>Kills every process in the job. Does nothing once they have all gone.</summary>
    public void Terminate(uint exitCode)
    {
        if (handle != 0)
            _ = NativeMethods.TerminateJobObject(handle, exitCode);
    }

    public void Dispose()
    {
        if (handle != 0)
        {
            NativeMethods.CloseHandle(handle);
            handle = 0;
        }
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
        if (!NativeMethods.SetInformationJobObject(handle, NativeMethods.JobObjectExtendedLimitInformation, &info,
                (uint)sizeof(NativeMethods.JobExtendedLimitInformation)))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not set the limits of the sandbox's job object.");
        }

        var restrictions = NativeMethods.JobObjectUiLimitAll;
        if (!NativeMethods.SetInformationJobObject(handle, NativeMethods.JobObjectBasicUiRestrictions, &restrictions,
                sizeof(uint)))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Windows could not set the interface limits of the sandbox's job object.");
        }
    }
}
