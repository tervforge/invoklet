using Invoklet.Sandbox.Windows;
using Xunit;

namespace Invoklet.Sandbox.Tests.Windows;

/// <summary>Which journals a sweep may act on. The checks are on names and paths only, so they run everywhere.</summary>
[Trait("Platform", "Independent")]
public sealed class JournalEntryTests
{
    private const string Prefix = "Invoklet.Sandbox";
    private const string Hex = "0123456789abcdef0123456789abcdef";

    private static string Root => Path.GetTempPath();

    private static JournalEntry Entry(string profileName, string temporaryFolder) =>
        new(profileName, "S-1-15-2-1", temporaryFolder, []);

    [Fact]
    public void IsOwnedBy_WhatTheSandboxWrites_IsTrue()
    {
        // Arrange
        var sut = Entry($"{Prefix}.{Hex}", Path.Combine(Root, "invoklet-sandbox-abc123"));

        // Act
        var owned = sut.IsOwnedBy(Prefix, Root);

        // Assert
        Assert.True(owned);
    }

    [Theory]
    [InlineData("Other.0123456789abcdef0123456789abcdef")]
    [InlineData("Invoklet.Sandbox.short")]
    [InlineData("Invoklet.Sandbox.0123456789ABCDEF0123456789ABCDEF")]
    [InlineData("Invoklet.Sandbox0123456789abcdef0123456789abcdef")]
    public void IsOwnedBy_ProfileOfAnotherShape_IsFalse(string profileName)
    {
        // Arrange
        var sut = Entry(profileName, Path.Combine(Root, "invoklet-sandbox-abc123"));

        // Act
        var owned = sut.IsOwnedBy(Prefix, Root);

        // Assert
        Assert.False(owned);
    }

    [Theory]
    [InlineData("documents")]
    [InlineData("invoklet-sandbox-")]
    [InlineData("invoklet-sandbox-abc/inner")]
    [InlineData("invoklet-sandbox-abc/../../elsewhere")]
    public void IsOwnedBy_FolderThatIsNotARunsOwn_IsFalse(string relative)
    {
        // Arrange
        var sut = Entry($"{Prefix}.{Hex}", Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar)));

        // Act
        var owned = sut.IsOwnedBy(Prefix, Root);

        // Assert
        Assert.False(owned);
    }

    [Fact]
    public void IsOwnedBy_RelativeFolder_IsFalse()
    {
        // Arrange
        var sut = Entry($"{Prefix}.{Hex}", "invoklet-sandbox-abc123");

        // Act
        var owned = sut.IsOwnedBy(Prefix, Root);

        // Assert
        Assert.False(owned);
    }
}
