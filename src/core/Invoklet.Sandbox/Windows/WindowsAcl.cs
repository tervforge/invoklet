using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Invoklet.Sandbox.Windows;

/// <summary>
/// Adds and removes the AppContainer's entries in the access lists of files and folders. A folder's read or modify
/// entry is inherited by everything under it; a traverse entry is on the folder alone and is written through a handle,
/// so Windows does not walk everything under the folder to rewrite inherited entries. Edits are serialized across
/// processes of the same user session, since each one reads the whole list and writes it back.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsAcl
{
    private const string MutexName = @"Local\Invoklet.Sandbox.Acl";

    /// <summary>How long an edit waits for another run's edit. Windows rewrites the entries of everything under a
    /// folder when its list changes, so a large tree can take a while, but a run never waits forever: past this the
    /// edit fails as an <see cref="IOException"/>, which refuses the start or leaves the cleanup to a later sweep.</summary>
    internal static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(30);
    private const int GenericRead = unchecked((int)0x80000000);
    private const int GenericExecute = 0x20000000;

    /// <summary>ALL RESTRICTED APPLICATION PACKAGES: what every AppContainer, the less privileged one the sandbox runs
    /// as included, may already do, such as read Program Files. ALL APPLICATION PACKAGES (S-1-15-2-1) does not count:
    /// the sandbox is not in it.</summary>
    private static readonly SecurityIdentifier AllApplicationPackages = new("S-1-15-2-2");

    /// <summary>Gives <paramref name="sid"/> the access of <paramref name="grant"/>. Returns false, changing nothing,
    /// when the path does not exist or every AppContainer may already read it, as Program Files and the Windows folder
    /// allow; so system folders are never touched and need no administrator rights.</summary>
    /// <exception cref="UnauthorizedAccessException">The user may not change the path's access list.</exception>
    public static bool Grant(WindowsGrant grant, SecurityIdentifier sid) => WithLock(() =>
    {
        var item = Item(grant.Path);
        if (item is null)
            return false;
        var security = Security(item);
        if (grant.Access != WindowsAccess.Modify && OpenToAllApplicationPackages(security, item is DirectoryInfo))
            return false;
        foreach (var rule in Rules(grant.Access, sid, item is DirectoryInfo))
            security.AddAccessRule(rule);
        Persist(item, security, passDown: grant.Access != WindowsAccess.Traverse);
        return true;
    });

    /// <summary>Removes every entry <paramref name="sid"/> has on <paramref name="path"/>; does nothing when there is
    /// none or the path has gone.</summary>
    public static void Revoke(string path, SecurityIdentifier sid) => WithLock(() =>
    {
        var item = Item(path);
        if (item is null)
            return false;
        var security = Security(item);
        var rules = security.GetAccessRules(true, false, typeof(SecurityIdentifier));
        var passDown = false;
        foreach (FileSystemAccessRule rule in rules)
            passDown |= rule.IdentityReference.Equals(sid) && rule.InheritanceFlags != InheritanceFlags.None;
        security.PurgeAccessRules(sid);
        if (security.GetAccessRules(true, false, typeof(SecurityIdentifier)).Count != rules.Count)
            Persist(item, security, passDown);
        return true;
    });

    /// <summary>The rights an entry of <paramref name="access"/> gives, as the tests compare them.</summary>
    public static FileSystemRights Rights(WindowsAccess access) => access switch
    {
        WindowsAccess.Traverse => FileSystemRights.Traverse | FileSystemRights.Synchronize,
        WindowsAccess.ReadExecute => FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize,
        _ => FileSystemRights.Modify | FileSystemRights.Synchronize,
    };

    /// <summary>What a modify grant gives the granted file or folder itself: everything but deleting or renaming it, so
    /// a run cannot swap the folder it was given for a link to somewhere else.</summary>
    public static FileSystemRights RootRights => Rights(WindowsAccess.Modify) & ~FileSystemRights.Delete;

    /// <summary>
    /// The entries for a grant. A modify grant is split: the granted item itself gets <see cref="RootRights"/>, and an
    /// entry that only passes down gives full modify to what is under a folder.
    /// </summary>
    internal static IEnumerable<FileSystemAccessRule> Rules(WindowsAccess access, SecurityIdentifier sid, bool folder)
    {
        const InheritanceFlags Down = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        switch (access)
        {
            case WindowsAccess.Traverse:
                yield return new(sid, Rights(access), InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow);
                break;
            case WindowsAccess.ReadExecute:
                yield return new(sid, Rights(access), folder ? Down : InheritanceFlags.None, PropagationFlags.None,
                    AccessControlType.Allow);
                break;
            default:
                yield return new(sid, RootRights, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow);
                if (folder)
                {
                    yield return new(sid, Rights(access), Down, PropagationFlags.InheritOnly, AccessControlType.Allow);
                }
                break;
        }
    }

    /// <summary>Whether every less privileged AppContainer may already read <paramref name="security"/>'s item and, for a folder,
    /// everything under it. Program Files and its folders split this over two entries: one for the folder itself
    /// (read and execute) and one that only passes down to what is under it (generic read and execute), so the two
    /// halves are looked for separately.</summary>
    internal static bool OpenToAllApplicationPackages(FileSystemSecurity security, bool folder)
    {
        var itself = false;
        var under = !folder;
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType != AccessControlType.Allow || !rule.IdentityReference.Equals(AllApplicationPackages))
                continue;
            var mask = (int)rule.FileSystemRights;
            var reads = (mask & (int)FileSystemRights.ReadAndExecute) == (int)FileSystemRights.ReadAndExecute
                        || ((mask & GenericRead) != 0 && (mask & GenericExecute) != 0);
            if (!reads)
                continue;
            if ((rule.PropagationFlags & PropagationFlags.InheritOnly) == 0)
                itself = true;
            if (rule.InheritanceFlags == (InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit)
                && (rule.PropagationFlags & PropagationFlags.NoPropagateInherit) == 0)
                under = true;
        }
        return itself && under;
    }

    private static FileSystemInfo? Item(string path) =>
        Directory.Exists(path) ? new DirectoryInfo(path)
        : File.Exists(path) ? new FileInfo(path)
        : null;

    private static FileSystemSecurity Security(FileSystemInfo item) => item switch
    {
        DirectoryInfo folder => folder.GetAccessControl(AccessControlSections.Access),
        FileInfo file => file.GetAccessControl(AccessControlSections.Access),
        _ => throw new ArgumentOutOfRangeException(nameof(item)),
    };

    /// <summary>
    /// Writes the access list. With <paramref name="passDown"/> Windows also rewrites the inherited entries of
    /// everything under a folder, which a grant that is inherited needs. Without it the list is written through a
    /// handle to the item alone, which does not touch what is under it.
    /// </summary>
    private static unsafe void Persist(FileSystemInfo item, FileSystemSecurity security, bool passDown)
    {
        if (!passDown)
        {
            using var handle = NativeMethods.CreateFile(item.FullName, NativeMethods.WriteDac | NativeMethods.ReadControl,
                NativeMethods.FileShareAll, 0, NativeMethods.OpenExisting,
                NativeMethods.FileFlagBackupSemantics | NativeMethods.FileFlagOpenReparsePoint, 0);
            if (handle.IsInvalid)
                throw new IOException($"Windows could not open {item.FullName} to change its access list.",
                    Marshal.GetHRForLastWin32Error());
            var descriptor = security.GetSecurityDescriptorBinaryForm();
            fixed (byte* pointer = descriptor)
            {
                if (!NativeMethods.SetKernelObjectSecurity(handle, NativeMethods.DaclSecurityInformation, pointer))
                    throw new IOException($"Windows could not change the access list of {item.FullName}.",
                        Marshal.GetHRForLastWin32Error());
            }
            return;
        }
        switch (item)
        {
            case DirectoryInfo folder:
                folder.SetAccessControl((DirectorySecurity)security);
                break;
            case FileInfo file:
                file.SetAccessControl((FileSecurity)security);
                break;
        }
    }

    private static bool WithLock(Func<bool> edit)
    {
        using var mutex = new Mutex(false, MutexName);
        try
        {
            if (!mutex.WaitOne(LockTimeout))
                throw new IOException("Another sandbox run kept the access lists locked for more than 30 seconds.");
        }
        catch (AbandonedMutexException)
        {
            // A process died while it held the lock; the lock is ours now.
        }
        try
        {
            return edit();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }
}
