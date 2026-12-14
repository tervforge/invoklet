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
    [InlineData("D:PAI(A;;0x1200a9;;;AC)(A;OICIIO;GXGR;;;AC)", true)]
    [InlineData("D:AI(A;ID;0x1200a9;;;AC)(A;OICIIOID;GXGR;;;AC)", true)]
    [InlineData("D:(A;OICI;0x1200a9;;;AC)", true)]
    [InlineData("D:(A;;0x1200a9;;;AC)", false)]
    [InlineData("D:(A;OICIIO;GXGR;;;AC)", false)]
    [InlineData("D:(A;OICI;0x1200a9;;;BU)", false)]
    [InlineData("D:(A;OICINP;0x1200a9;;;AC)", false)]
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
    [InlineData("D:AI(A;ID;0x1200a9;;;AC)", true)]
    [InlineData("D:(A;ID;0x1200a9;;;BU)", false)]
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
}
