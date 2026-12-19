using Invoklet.Sandbox.Windows;
using Xunit;

namespace Invoklet.Sandbox.Tests.Windows;

/// <summary>When a profile counts as deleted, so its journal may go. Plain result codes, so the checks run everywhere.</summary>
[Trait("Platform", "Independent")]
public sealed class ProfileDeletionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(unchecked((int)0x80070002))]
    [InlineData(unchecked((int)0x80070003))]
    [InlineData(unchecked((int)0x80070490))]
    public void IsGone_DeletedOrNotThere_IsTrue(int result)
    {
        // Act
        var gone = ProfileDeletion.IsGone(result);

        // Assert
        Assert.True(gone);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070005))]
    [InlineData(unchecked((int)0x80070020))]
    [InlineData(unchecked((int)0x80004005))]
    public void IsGone_AnyOtherFailure_IsFalse(int result)
    {
        // Act
        var gone = ProfileDeletion.IsGone(result);

        // Assert
        Assert.False(gone);
    }
}
