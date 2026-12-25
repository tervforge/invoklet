using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Invoklet.Sandbox.Tests.Infrastructure;
using Invoklet.Sandbox.Windows;
using Xunit;

namespace Invoklet.Sandbox.Tests.Windows;

/// <summary>Which folders the Windows sandbox leaves alone because every AppContainer may already read them. Granting
/// such a folder would write an entry on every file under it, which for the dotnet installation takes most of a
/// minute on each run and each cleanup.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsAclTests
{
    public WindowsAclTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Access lists are read on Windows only.");
    }

    [Theory]
    // Program Files and its folders: read and execute on the folder, generic read and execute passed down.
    [InlineData("D:PAI(A;;0x1200a9;;;S-1-15-2-2)(A;OICIIO;GXGR;;;S-1-15-2-2)", true)]
    [InlineData("D:AI(A;ID;0x1200a9;;;S-1-15-2-2)(A;OICIIOID;GXGR;;;S-1-15-2-2)", true)]
    [InlineData("D:(A;OICI;0x1200a9;;;S-1-15-2-2)", true)]
    [InlineData("D:(A;;0x1200a9;;;S-1-15-2-2)", false)]
    [InlineData("D:(A;OICIIO;GXGR;;;S-1-15-2-2)", false)]
    [InlineData("D:(A;OICI;0x1200a9;;;BU)", false)]
    [InlineData("D:(A;OICINP;0x1200a9;;;S-1-15-2-2)", false)]
    // Open to ALL APPLICATION PACKAGES only, which the less privileged sandbox is not in.
    [InlineData("D:(A;OICI;0x1200a9;;;AC)", false)]
    public void OpenToAllApplicationPackages_Folder(string sddl, bool expected)
    {
        // Arrange
        var security = new DirectorySecurity();
        security.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);

        // Act
        var result = WindowsAcl.OpenToAllApplicationPackages(security, folder: true);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("D:AI(A;ID;0x1200a9;;;S-1-15-2-2)", true)]
    [InlineData("D:(A;ID;0x1200a9;;;BU)", false)]
    [InlineData("D:AI(A;ID;0x1200a9;;;AC)", false)]
    public void OpenToAllApplicationPackages_File(string sddl, bool expected)
    {
        // Arrange
        var security = new FileSecurity();
        security.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);

        // Act
        var result = WindowsAcl.OpenToAllApplicationPackages(security, folder: false);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Grant_DotnetInProgramFiles_ChangesNothing()
    {
        // Arrange
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        Assert.SkipUnless(DotnetHost.Root.StartsWith(programFiles + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
            $"dotnet is not under {programFiles} here.");
        var sid = new SecurityIdentifier("S-1-15-2-1111-2222-3333-4444-5555-6666-7777");

        // Act
        var granted = WindowsAcl.Grant(new WindowsGrant(DotnetHost.Root, WindowsAccess.ReadExecute), sid);

        // Assert
        if (granted)
            WindowsAcl.Revoke(DotnetHost.Root, sid);
        Assert.False(granted);
    }

    [Fact]
    public void Rules_ModifyFolder_FolderItselfCannotBeDeleted()
    {
        // Arrange
        var sid = new SecurityIdentifier("S-1-15-2-1111-2222-3333-4444-5555-6666-7777");

        // Act
        var rules = WindowsAcl.Rules(WindowsAccess.Modify, sid, folder: true).ToList();

        // Assert
        var itself = Assert.Single(rules, r => (r.PropagationFlags & PropagationFlags.InheritOnly) == 0);
        Assert.Equal(InheritanceFlags.None, itself.InheritanceFlags);
        Assert.Equal((FileSystemRights)0, itself.FileSystemRights & FileSystemRights.Delete);
        var under = Assert.Single(rules, r => (r.PropagationFlags & PropagationFlags.InheritOnly) != 0);
        Assert.Equal(WindowsAcl.Rights(WindowsAccess.Modify), under.FileSystemRights);
    }

    [Fact]
    public void Grant_Traverse_AddsOneEntryOnTheFolderAlone()
    {
        // Arrange
        var folder = Directory.CreateTempSubdirectory("invoklet-acl-").FullName;
        var child = Directory.CreateDirectory(Path.Combine(folder, "child")).FullName;
        var sid = new SecurityIdentifier("S-1-15-2-1111-2222-3333-4444-5555-6666-7777");
        var childBefore = new DirectoryInfo(child).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);

        try
        {
            // Act
            var granted = WindowsAcl.Grant(new WindowsGrant(folder, WindowsAccess.Traverse), sid);

            // Assert
            Assert.True(granted);
            var entries = new DirectoryInfo(folder).GetAccessControl()
                .GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
                .Where(r => r.IdentityReference.Equals(sid)).ToList();
            var entry = Assert.Single(entries);
            Assert.Equal(InheritanceFlags.None, entry.InheritanceFlags);
            Assert.Equal(childBefore,
                new DirectoryInfo(child).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access));
        }
        finally
        {
            WindowsAcl.Revoke(folder, sid);
            Directory.Delete(folder, recursive: true);
        }
    }
}
