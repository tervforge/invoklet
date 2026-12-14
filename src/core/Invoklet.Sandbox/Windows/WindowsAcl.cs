using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Invoklet.Sandbox.Windows;

/// <summary>
/// Adds and removes the AppContainer's entries in the access lists of files and folders. A folder's entry is inherited
/// by everything under it. Edits are serialized across processes of the same user session, since each one reads the
/// whole list and writes it back.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsAcl
{
    private const string MutexName = @"Local\Invoklet.Sandbox.Acl";
    private const int GenericRead = unchecked((int)0x80000000);
    private const int GenericExecute = 0x20000000;

    /// <summary>ALL APPLICATION PACKAGES: what every AppContainer may already do, such as read Program Files.</summary>
    private static readonly SecurityIdentifier AllApplicationPackages = new("S-1-15-2-1");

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
        security.AddAccessRule(Rule(grant.Access, sid, item is DirectoryInfo));
        Persist(item, security);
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
        var before = security.GetAccessRules(true, false, typeof(SecurityIdentifier)).Count;
        security.PurgeAccessRules(sid);
        if (security.GetAccessRules(true, false, typeof(SecurityIdentifier)).Count != before)
            Persist(item, security);
        return true;
    });

    /// <summary>The rights an entry of <paramref name="access"/> gives, as the tests compare them.</summary>
    public static FileSystemRights Rights(WindowsAccess access) => access switch
    {
        WindowsAccess.Traverse => FileSystemRights.Traverse | FileSystemRights.Synchronize,
        WindowsAccess.ReadExecute => FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize,
        _ => FileSystemRights.Modify | FileSystemRights.Synchronize,
    };

    private static FileSystemAccessRule Rule(WindowsAccess access, SecurityIdentifier sid, bool folder)
    {
        var inheritance = folder && access != WindowsAccess.Traverse
            ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit
            : InheritanceFlags.None;
        return new FileSystemAccessRule(sid, Rights(access), inheritance, PropagationFlags.None, AccessControlType.Allow);
    }

    private static bool OpenToAllApplicationPackages(FileSystemSecurity security, bool folder)
    {
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType != AccessControlType.Allow || !rule.IdentityReference.Equals(AllApplicationPackages))
                continue;
            var mask = (int)rule.FileSystemRights;
            var reads = (mask & (int)FileSystemRights.ReadAndExecute) == (int)FileSystemRights.ReadAndExecute
                        || ((mask & GenericRead) != 0 && (mask & GenericExecute) != 0);
            var reachesEverything = !folder
                || rule.InheritanceFlags == (InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit);
            if (reads && reachesEverything && (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0)
                return true;
        }
        return false;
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

    private static void Persist(FileSystemInfo item, FileSystemSecurity security)
    {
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
            mutex.WaitOne();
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
