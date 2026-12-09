using Invoklet.NonUI.Tests.App.Services.Recovery.Fixtures;
using Invoklet.Services;
using Invoklet.Services.Recovery;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services.Recovery;

[Trait("Platform", "Independent")]
public sealed class DraftRecoveryTests
{
    [Fact]
    public async Task RestoreAsync_RecoveryOff_RestoresTheFileSessionOnly()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var sut = fixture.CreateSut(enabled: false);

        // Act
        await sut.RestoreAsync();

        // Assert
        fixture.Workspace.Verify(item => item.RestoreSession(), Times.Once);
        fixture.Coordinator.Verify(item => item.LoadAsync(), Times.Never);
    }

    [Fact]
    public async Task RestoreAsync_ACheckpoint_RestoresItsDraftsAndRecordsTheSession()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var draft = DraftRecoveryFixture.Draft();
        var snapshot = new RecoverySnapshot { Revision = 4, Tabs = [draft], ActiveTab = draft.Id };
        fixture.Coordinator.Setup(item => item.LoadAsync()).ReturnsAsync(new LoadedRecoverySession(snapshot, [], "Some drafts were skipped."));
        var sut = fixture.CreateSut();

        // Act
        await sut.RestoreAsync();

        // Assert
        fixture.Workspace.Verify(item => item.RestoreDrafts(snapshot.Tabs, draft.Id), Times.Once);
        fixture.Workspace.Verify(item => item.PersistSession(), Times.Once);
        fixture.Workspace.Verify(item => item.RestoreSession(), Times.Never);
        fixture.Workspace.Verify(item => item.ShowNotice("Some drafts were skipped."), Times.Once);
    }

    [Fact]
    public async Task RestoreAsync_NoCheckpointButDraftsOfAnotherWindow_RestoresTheFileSessionAndImportsThem()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var draft = DraftRecoveryFixture.Draft();
        fixture.Coordinator.Setup(item => item.LoadAsync())
            .ReturnsAsync(new LoadedRecoverySession(null, [new RecoveryImport("other", 2, [draft])], null));
        var sut = fixture.CreateSut();

        // Act
        await sut.RestoreAsync();

        // Assert
        fixture.Workspace.Verify(item => item.RestoreSession(), Times.Once);
        fixture.Workspace.Verify(item => item.ImportDrafts(It.Is<IReadOnlyList<RecoveryTab>>(tabs => tabs.Count == 1)), Times.Once);
    }

    [Fact]
    public async Task RestoreAsync_UnreadableDrafts_TurnsRecoveryOffAndFallsBackToTheFileSession()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        fixture.Coordinator.Setup(item => item.LoadAsync()).ThrowsAsync(new InvalidDataException());
        fixture.Store.SetupGet(item => item.Warning).Returns("The stash is damaged.");
        var sut = fixture.CreateSut();

        // Act
        await sut.RestoreAsync();

        // Assert
        Assert.False(sut.IsOn);
        fixture.Workspace.Verify(item => item.RestoreSession(), Times.Once);
        fixture.Workspace.Verify(item => item.ShowNotice(It.Is<string>(notice => notice.EndsWith("\nThe stash is damaged."))), Times.Once);
    }

    [Fact]
    public async Task RestoreAsync_CalledTwice_LoadsTheDraftsOnce()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var sut = fixture.CreateSut();

        // Act
        await sut.RestoreAsync();
        await sut.RestoreAsync();

        // Assert
        fixture.Coordinator.Verify(item => item.LoadAsync(), Times.Once);
    }

    [Fact]
    public async Task CheckpointAsync_AfterARestore_CommitsTheDraftsWithTheNextRevision()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var restored = DraftRecoveryFixture.Draft();
        fixture.Coordinator.Setup(item => item.LoadAsync())
            .ReturnsAsync(new LoadedRecoverySession(new RecoverySnapshot { Revision = 4, Tabs = [restored] }, [], null));
        var draft = DraftRecoveryFixture.Draft();
        var tab = fixture.Open(draft);
        fixture.Workspace.Setup(item => item.WaitForPendingWorkAsync(null)).ReturnsAsync([tab]);
        fixture.Workspace.SetupGet(item => item.ActiveTabId).Returns(draft.Id);
        var sut = fixture.CreateSut();
        await sut.RestoreAsync();

        // Act
        var saved = await sut.CheckpointAsync();

        // Assert
        Assert.True(saved);
        fixture.Coordinator.Verify(item => item.CommitAsync(It.Is<RecoverySnapshot>(snapshot =>
            snapshot.Revision == 5 && snapshot.Tabs.Single() == draft && snapshot.ActiveTab == draft.Id)), Times.Once);
    }

    [Fact]
    public async Task CheckpointAsync_TheCommitFails_SaysSoAndReportsFalse()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        fixture.Coordinator.Setup(item => item.CommitAsync(It.IsAny<RecoverySnapshot>())).ThrowsAsync(new IOException());
        var sut = fixture.CreateSut();

        // Act
        var saved = await sut.CheckpointAsync();

        // Assert
        Assert.False(saved);
        fixture.Windows.Verify(item => item.ShowErrorAsync("Drafts Not Saved", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task ConfirmExitAsync_RecoveryOff_LeavesItToTheNormalConfirmations()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var sut = fixture.CreateSut(enabled: false);

        // Act
        var mayClose = await sut.ConfirmExitAsync();

        // Assert
        Assert.Null(mayClose);
    }

    [Fact]
    public async Task ConfirmExitAsync_NoUnsavedTabs_CheckpointsWithoutAsking()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var sut = fixture.CreateSut();

        // Act
        var mayClose = await sut.ConfirmExitAsync();

        // Assert
        Assert.True(mayClose);
        fixture.Windows.Verify(item => item.ShowExitUnsavedDialogAsync(It.IsAny<IReadOnlyList<string>>()), Times.Never);
        fixture.Coordinator.Verify(item => item.CommitAsync(It.IsAny<RecoverySnapshot>()), Times.Once);
    }

    [Theory]
    [InlineData(ExitUnsavedChoice.KeepInStash, true, 1)]
    [InlineData(ExitUnsavedChoice.Cancel, false, 0)]
    public async Task ConfirmExitAsync_UnsavedTabs_FollowsTheChoice(ExitUnsavedChoice choice, bool expected, int commits)
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var tab = fixture.Open(DraftRecoveryFixture.Draft(), dirty: true, name: "Report.inv");
        fixture.Workspace.Setup(item => item.WaitForPendingWorkAsync(null)).ReturnsAsync([tab]);
        fixture.Windows.Setup(item => item.ShowExitUnsavedDialogAsync(It.Is<IReadOnlyList<string>>(names => names.SequenceEqual(new[] { "Report.inv" }))))
            .ReturnsAsync(choice);
        var sut = fixture.CreateSut();

        // Act
        var mayClose = await sut.ConfirmExitAsync();

        // Assert
        Assert.Equal(expected, mayClose);
        fixture.Coordinator.Verify(item => item.CommitAsync(It.IsAny<RecoverySnapshot>()), Times.Exactly(commits));
    }

    [Fact]
    public async Task ConfirmExitAsync_SaveAllIsCancelled_StaysOpenWithoutACheckpoint()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var tab = fixture.Open(DraftRecoveryFixture.Draft(), dirty: true);
        fixture.Workspace.Setup(item => item.WaitForPendingWorkAsync(null)).ReturnsAsync([tab]);
        fixture.Windows.Setup(item => item.ShowExitUnsavedDialogAsync(It.IsAny<IReadOnlyList<string>>())).ReturnsAsync(ExitUnsavedChoice.SaveAll);
        fixture.Workspace.Setup(item => item.SaveAllAsync(It.IsAny<IReadOnlyList<DraftTab>>())).ReturnsAsync(false);
        var sut = fixture.CreateSut();

        // Act
        var mayClose = await sut.ConfirmExitAsync();

        // Assert
        Assert.False(mayClose);
        fixture.Coordinator.Verify(item => item.CommitAsync(It.IsAny<RecoverySnapshot>()), Times.Never);
    }

    [Fact]
    public async Task ConfirmExitAsync_PendingWorkFails_ClosesNothing()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        fixture.Workspace.Setup(item => item.WaitForPendingWorkAsync(null)).ThrowsAsync(new IOException());
        var sut = fixture.CreateSut();

        // Act
        var mayClose = await sut.ConfirmExitAsync();

        // Assert
        Assert.False(mayClose);
        fixture.Windows.Verify(item => item.ShowErrorAsync("Not Closed", It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task CloseTabAsync_ChangesNotResolved_KeepsTheTab()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var closed = false;
        var sut = fixture.CreateSut();

        // Act
        await sut.CloseTabAsync(new object(), () => Task.FromResult(false), () => closed = true);

        // Assert
        Assert.False(closed);
        fixture.Coordinator.Verify(item => item.CommitAsync(It.IsAny<RecoverySnapshot>()), Times.Never);
    }

    [Fact]
    public async Task CloseTabAsync_Resolved_CheckpointsWithoutTheTabThenClosesIt()
    {
        // Arrange
        var fixture = new DraftRecoveryFixture();
        var tab = new object();
        var calls = new List<string>();
        fixture.Coordinator.Setup(item => item.CommitAsync(It.IsAny<RecoverySnapshot>()))
            .Callback(() => calls.Add("checkpoint")).Returns(Task.CompletedTask);
        var sut = fixture.CreateSut();

        // Act
        await sut.CloseTabAsync(tab, () => Task.FromResult(true), () => calls.Add("close"));

        // Assert
        Assert.Equal(["checkpoint", "close"], calls);
        fixture.Workspace.Verify(item => item.WaitForPendingWorkAsync(tab), Times.Once);
    }
}
