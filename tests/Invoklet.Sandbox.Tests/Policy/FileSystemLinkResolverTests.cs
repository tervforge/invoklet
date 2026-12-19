using Xunit;

namespace Invoklet.Sandbox.Tests.Policy;

// Creates real folders and links: the resolver's whole job is to read them.
[Trait("Category", "Integration")]
public sealed class FileSystemLinkResolverTests
{
    [Fact]
    public void Resolve_PathWithoutLinks_ReturnsItUnchanged()
    {
        // Arrange
        using var fixture = new FileSystemLinkResolverFixture();
        var folder = fixture.Folder("plain");
        var sut = fixture.CreateSut();

        // Act
        var resolved = sut.Resolve(Path.Combine(folder, "file.txt"));

        // Assert
        Assert.Equal(Path.Combine(folder, "file.txt"), resolved);
    }

    [Fact]
    public void Resolve_PathThroughFolderLink_ReturnsPathInTarget()
    {
        // Arrange
        using var fixture = new FileSystemLinkResolverFixture();
        var target = fixture.Folder("target");
        var link = fixture.FolderLink("link", target);
        var sut = fixture.CreateSut();

        // Act
        var resolved = sut.Resolve(Path.Combine(link, "file.txt"));

        // Assert
        Assert.Equal(Path.Combine(target, "file.txt"), resolved);
    }

    [Fact]
    public void Resolve_RelativeLink_IsResolvedFromTheLinksFolder()
    {
        // Arrange
        using var fixture = new FileSystemLinkResolverFixture();
        var target = fixture.Folder("target");
        var link = fixture.FolderLink("link", "target");
        var sut = fixture.CreateSut();

        // Act
        var resolved = sut.Resolve(link);

        // Assert
        Assert.Equal(target, resolved);
    }

    [Fact]
    public void Resolve_LinkToLink_ReturnsFinalTarget()
    {
        // Arrange
        using var fixture = new FileSystemLinkResolverFixture();
        var target = fixture.Folder("target");
        var middle = fixture.FolderLink("middle", target);
        var outer = fixture.FolderLink("outer", middle);
        var sut = fixture.CreateSut();

        // Act
        var resolved = sut.Resolve(Path.Combine(outer, "scripts"));

        // Assert
        Assert.Equal(Path.Combine(target, "scripts"), resolved);
    }

    [Fact]
    public void Resolve_LoopOfLinks_Throws()
    {
        // Arrange
        using var fixture = new FileSystemLinkResolverFixture();
        var first = Path.Combine(fixture.Root, "first");
        fixture.FolderLink("second", first);
        fixture.FolderLink("first", Path.Combine(fixture.Root, "second"));
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.Resolve(Path.Combine(first, "file.txt")));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Fact]
    public void Resolve_MissingPart_IsKept()
    {
        // Arrange
        using var fixture = new FileSystemLinkResolverFixture();
        var target = fixture.Folder("target");
        var link = fixture.FolderLink("link", target);
        var sut = fixture.CreateSut();

        // Act
        var resolved = sut.Resolve(Path.Combine(link, "not-yet", "output.txt"));

        // Assert
        Assert.Equal(Path.Combine(target, "not-yet", "output.txt"), resolved);
    }

    [Fact]
    public void Resolve_MacOsVar_ReturnsPrivateVar()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "/var is a link to /private/var on macOS only.");

        // Arrange
        var sut = new FileSystemLinkResolver();

        // Act
        var resolved = sut.Resolve("/var/tmp");

        // Assert
        Assert.Equal("/private/var/tmp", resolved);
    }

    [Fact]
    public void Resolve_LinkInAFolderOthersCanChange_Throws()
    {
        // Arrange
        // An earlier run that could write the folder may have put the link there, pointing at a secret.
        using var fixture = new FileSystemLinkResolverFixture();
        var target = fixture.Folder("target");
        var link = fixture.FolderLink("link", target);
        var sut = new FileSystemLinkResolver(_ => false);

        // Act
        var exception = Assert.Throws<SandboxPolicyException>(() => sut.Resolve(Path.Combine(link, "data.json")));

        // Assert
        Assert.Contains(link, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void OnlyRootCanChange_FolderOthersMayWrite_IsFalse()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows follows every link.");

        // Arrange
        using var fixture = new FileSystemLinkResolverFixture();
        var folder = fixture.Folder("shared");
        File.SetUnixFileMode(folder, (UnixFileMode)0b111_111_111);

        // Act
        var trusted = LinkTrust.OnlyRootCanChange(folder);

        // Assert
        Assert.False(trusted);
    }

    [Fact]
    public void OnlyRootCanChange_RootFolder_IsTrue()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows follows every link.");

        // Act
        var trusted = LinkTrust.OnlyRootCanChange("/");

        // Assert
        Assert.True(trusted);
    }

    [Fact]
    public void OnlyRootCanChange_FolderOfAnotherUser_IsFalse()
    {
        Assert.SkipUnless(Environment.IsPrivilegedProcess && OperatingSystem.IsLinux(), "Giving a folder away needs root.");

        // Arrange
        using var fixture = new FileSystemLinkResolverFixture();
        var folder = fixture.Folder("theirs");
        using (var chown = System.Diagnostics.Process.Start("chown", ["65534", folder]))
            chown.WaitForExit();

        // Act
        var trusted = LinkTrust.OnlyRootCanChange(folder);

        // Assert
        Assert.False(trusted);
    }
}
