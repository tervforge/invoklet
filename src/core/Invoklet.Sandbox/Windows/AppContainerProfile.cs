using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace Invoklet.Sandbox.Windows;

/// <summary>
/// One AppContainer profile, made for one run and deleted after it. A profile per run gives every run its own SID, so
/// one script never sees the files granted to another that runs at the same time. Making a profile needs no
/// administrator rights.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class AppContainerProfile : IDisposable
{
    /// <summary>The longest AppContainer name Windows accepts.</summary>
    public const int MaximumNameLength = 64;

    private nint sid;

    private AppContainerProfile(string name, nint sid)
    {
        Name = name;
        this.sid = sid;
        Sid = new SecurityIdentifier(sid);
    }

    /// <summary>The profile's name, which the journal records so that a crashed run's profile can be deleted later.</summary>
    public string Name { get; }

    /// <summary>The AppContainer SID every grant of the run is made to.</summary>
    public SecurityIdentifier Sid { get; }

    /// <summary>The SID as Windows wants it in SECURITY_CAPABILITIES; valid until the profile is disposed.</summary>
    public nint NativeSid => sid;

    /// <summary>A name for a new run: the prefix, a dot and 32 hexadecimal digits.</summary>
    public static string NewName(string prefix) => $"{prefix}.{Guid.NewGuid():N}";

    /// <summary>The SID Windows gives the AppContainer <paramref name="name"/>, whether or not its profile exists: it
    /// follows from the name alone.</summary>
    public static SecurityIdentifier SidOf(string name)
    {
        var result = NativeMethods.DeriveAppContainerSidFromAppContainerName(name, out var sid);
        if (result < 0)
            throw new Win32Exception(result, $"Windows could not derive the SID of the AppContainer {name} (0x{result:X8}).");
        try
        {
            return new SecurityIdentifier(sid);
        }
        finally
        {
            NativeMethods.FreeSid(sid);
        }
    }

    public static AppContainerProfile Create(string name)
    {
        var result = NativeMethods.CreateAppContainerProfile(
            name, name, "A script sandbox run of Invoklet.Sandbox.", 0, 0, out var sid);
        if (result == NativeMethods.HResultAlreadyExists)
            result = NativeMethods.DeriveAppContainerSidFromAppContainerName(name, out sid);
        if (result < 0)
            throw new Win32Exception(result, $"Windows could not create the AppContainer profile {name} (0x{result:X8}).");
        return new AppContainerProfile(name, sid);
    }

    /// <summary>Deletes the profile with <paramref name="name"/>, if there is one. Throws <see cref="IOException"/>
    /// when Windows could not delete it, so that the run's journal stays and a later sweep tries again.</summary>
    public static void Delete(string name)
    {
        var result = NativeMethods.DeleteAppContainerProfile(name);
        if (!ProfileDeletion.IsGone(result))
            throw new IOException($"Windows could not delete the AppContainer profile {name} (0x{result:X8}).", result);
    }

    public void Dispose()
    {
        if (sid != 0)
        {
            NativeMethods.FreeSid(sid);
            sid = 0;
        }
    }
}
