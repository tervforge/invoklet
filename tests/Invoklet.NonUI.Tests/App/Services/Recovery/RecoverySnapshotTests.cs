using Invoklet.Services.Recovery;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services.Recovery;

public sealed class RecoverySnapshotTests
{
    private static RecoveryTab Tab(bool dirty = false, string? path = null, string? original = null) => new()
    {
        EditorText = "",
        IsDirty = dirty,
        FilePath = path,
        OriginalPath = original,
    };

    [Fact]
    public void Keeps_PristineUntitledTab_IsFalse_DirtyFileAndImportedTabsAreKept()
    {
        // Arrange, Act, Assert
        Assert.False(RecoverySnapshot.Keeps(Tab()));
        Assert.True(RecoverySnapshot.Keeps(Tab(dirty: true)));
        Assert.True(RecoverySnapshot.Keeps(Tab(path: "/tmp/a.inv")));
        Assert.True(RecoverySnapshot.Keeps(Tab(original: "/tmp/a.inv")));
    }

    [Fact]
    public void Checkpoint_ActiveTabKept_StaysActive()
    {
        // Arrange
        var first = Tab(dirty: true);
        var second = Tab(dirty: true);

        // Act
        var snapshot = RecoverySnapshot.Checkpoint(4, [first, second], first.Id);

        // Assert
        Assert.Equal((4L, first.Id, 2), (snapshot.Revision, snapshot.ActiveTab, snapshot.Tabs.Count));
    }

    [Fact]
    public void Checkpoint_ActiveTabDropped_MakesTheLastKeptOneActive()
    {
        // Arrange
        var kept = Tab(dirty: true);
        var pristine = Tab();

        // Act
        var snapshot = RecoverySnapshot.Checkpoint(1, [kept, pristine], pristine.Id);

        // Assert
        Assert.Equal([kept], snapshot.Tabs);
        Assert.Equal(kept.Id, snapshot.ActiveTab);
    }

    [Fact]
    public void Checkpoint_NothingKept_HasNoActiveTab()
    {
        // Arrange, Act
        var snapshot = RecoverySnapshot.Checkpoint(1, [Tab()], null);

        // Assert
        Assert.Empty(snapshot.Tabs);
        Assert.Null(snapshot.ActiveTab);
    }

    [Fact]
    public void HasDuplicatePaths_SameFileTwiceUnderTheComparer_IsTrue()
    {
        // Arrange
        var snapshot = new RecoverySnapshot { Tabs = [Tab(path: "/s/A.inv"), Tab(path: "/s/a.inv"), Tab(dirty: true), Tab(dirty: true)] };

        // Act, Assert
        Assert.True(snapshot.HasDuplicatePaths(StringComparer.OrdinalIgnoreCase));
        Assert.False(snapshot.HasDuplicatePaths(StringComparer.Ordinal));
    }
}
