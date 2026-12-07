using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class ScriptsFolderRefreshTests
{
    [Fact]
    public async Task RefreshAsync_OlderWalkFinishesLast_KeepsTheNewerTree()
    {
        // Arrange
        var fixture = new ScriptsFolderRefreshFixture();
        var sut = fixture.CreateSut();
        var older = sut.RefreshAsync();
        var newer = sut.RefreshAsync();
        var (olderWalk, newerWalk) = (fixture.Walks.Dequeue(), fixture.Walks.Dequeue());

        // Act
        newerWalk.SetResult(ScriptsFolderRefreshFixture.Tree("new.inv"));
        olderWalk.SetResult(ScriptsFolderRefreshFixture.Tree("old.inv"));
        await Task.WhenAll(older, newer);

        // Assert
        Assert.Equal("new.inv", Assert.Single(Assert.Single(fixture.Applied)).Name);
    }

    [Fact]
    public async Task RefreshAsync_FolderStaysUnreadable_ReportsItOnceUntilAWalkSucceeds()
    {
        // Arrange
        var fixture = new ScriptsFolderRefreshFixture();
        var sut = fixture.CreateSut();

        // Act
        var first = sut.RefreshAsync();
        fixture.Walks.Dequeue().SetException(new IOException("gone"));
        await first;
        var second = sut.RefreshAsync();
        fixture.Walks.Dequeue().SetException(new IOException("still gone"));
        await second;
        var recovered = sut.RefreshAsync();
        fixture.Walks.Dequeue().SetResult(ScriptsFolderRefreshFixture.Tree("a.inv"));
        await recovered;
        var third = sut.RefreshAsync();
        fixture.Walks.Dequeue().SetException(new IOException("gone again"));
        await third;

        // Assert
        Assert.Equal(["gone", "gone again"], fixture.Reported.Select(e => e.Message));
        Assert.Single(fixture.Applied);
    }

    [Fact]
    public async Task RefreshAsync_AfterDispose_DoesNotWalk()
    {
        // Arrange
        var fixture = new ScriptsFolderRefreshFixture();
        var sut = fixture.CreateSut();
        sut.Dispose();

        // Act
        await sut.RefreshAsync();

        // Assert
        Assert.Empty(fixture.Walks);
    }
}
