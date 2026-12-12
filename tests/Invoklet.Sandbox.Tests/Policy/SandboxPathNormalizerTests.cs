using Moq;
using Xunit;

namespace Invoklet.Sandbox.Tests.Policy;

// Not Platform=Independent: what counts as a full path or a root differs between Windows and the others.
public sealed class SandboxPathNormalizerTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_EmptyPath_Throws(string path)
    {
        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.Normalize(path));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Theory]
    [InlineData("folder")]
    [InlineData("folder/file.txt")]
    [InlineData("./folder")]
    [InlineData("../folder")]
    public void Normalize_RelativePath_ThrowsNamingIt(string path)
    {
        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.Normalize(path));

        // Assert
        var policyException = Assert.IsType<SandboxPolicyException>(exception);
        Assert.Contains(path, policyException.Message, StringComparison.Ordinal);
        Assert.Contains("relative", policyException.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Normalize_NullCharacter_Throws()
    {
        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.Normalize(fixture.Absolute("a\0b")));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Fact]
    public void Normalize_Root_Throws()
    {
        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.Normalize(fixture.Root));

        // Assert
        var policyException = Assert.IsType<SandboxPolicyException>(exception);
        Assert.Contains("root", policyException.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Normalize_PathThatClimbsToRoot_Throws()
    {
        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.Normalize(fixture.Absolute("work", "..")));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Fact]
    public void Normalize_DotDot_IsCollapsedBeforeLinksAreResolved()
    {
        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();
        var expected = fixture.Absolute("work", "scripts");

        // Act
        var normalized = sut.Normalize(fixture.Absolute("work", "old", "..", "scripts"));

        // Assert
        Assert.Equal(expected, normalized);
        fixture.Links.Verify(x => x.Resolve(expected), Times.Once);
    }

    [Fact]
    public void Normalize_TrailingSeparator_IsTrimmed()
    {
        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();

        // Act
        var normalized = sut.Normalize(fixture.Absolute("work") + Path.DirectorySeparatorChar);

        // Assert
        Assert.Equal(fixture.Absolute("work"), normalized);
    }

    [Fact]
    public void Normalize_PathThroughLink_ReturnsTarget()
    {
        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        fixture.SetupLink(fixture.Absolute("var", "data"), fixture.Absolute("private", "var", "data"));
        var sut = fixture.CreateSut();

        // Act
        var normalized = sut.Normalize(fixture.Absolute("var", "data"));

        // Assert
        Assert.Equal(fixture.Absolute("private", "var", "data"), normalized);
    }

    [Fact]
    public void Normalize_LinkToRoot_Throws()
    {
        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        fixture.SetupLink(fixture.Absolute("everything"), fixture.Root);
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.Normalize(fixture.Absolute("everything")));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Theory]
    [InlineData(@"\\?\C:\Work\Scripts", @"C:\Work\Scripts")]
    [InlineData(@"\\?\UNC\server\share\scripts", @"\\server\share\scripts")]
    [InlineData(@"c:\work", @"C:\work")]
    [InlineData(@"C:/work/scripts", @"C:\work\scripts")]
    public void Normalize_WindowsSpelling_GivesPlainDrivePath(string path, string expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows path forms.");

        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();

        // Act
        var normalized = sut.Normalize(path);

        // Assert
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData(@"C:folder")]
    [InlineData(@"\folder")]
    public void Normalize_WindowsDriveOrRootRelative_Throws(string path)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows path forms.");

        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.Normalize(path));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Fact]
    public void Normalize_WindowsShare_Throws()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows path forms.");

        // Arrange
        var fixture = new SandboxPathNormalizerFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.Normalize(@"\\server\share"));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }
}
