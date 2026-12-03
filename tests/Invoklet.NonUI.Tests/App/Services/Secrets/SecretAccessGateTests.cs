using Invoklet.Contracts;
using Invoklet.NonUI.Tests.App.Services.Secrets.Fixtures;
using Invoklet.Services;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services.Secrets;

// The first time a script asks for a secret the user is asked; Always is kept in the settings, Once until Invoklet closes, a no not at all.
public sealed class SecretAccessGateTests
{
    [Fact]
    public async Task MayAccessAsync_AlwaysAllowed_KeepsTheScriptInTheSettings()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        var sut = fixture.CreateSut();

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.Equal([Path.GetFullPath(fixture.ScriptPath)], fixture.Settings.AllowedScripts);
        fixture.Preferences.Verify(p => p.Save(), Times.Once);
    }

    [Fact]
    public async Task MayAccessAsync_AScriptAlwaysAllowedBefore_AsksNoMore()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        await fixture.CreateSut().MayAccessAsync(fixture.Request(), CancellationToken.None);
        fixture.Answer = SecretAccessChoice.Deny;
        var sut = fixture.CreateSut();

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request("other", isSave: true), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.Equal([("report.inv", "billing", false)], fixture.Asked);
    }

    // A file another program changed (a new download, a replaced copy) is not the file the user allowed.
    [Fact]
    public async Task MayAccessAsync_AnAllowedScriptChangedByAnotherProgram_AsksAgain()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);
        fixture.FileContents = "BBBB";

        // Act
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Assert
        Assert.Equal(2, fixture.Asked.Count);
    }

    // The user's own edits, saved by Invoklet, keep the script allowed.
    [Theory]
    [InlineData(SecretAccessChoice.Once)]
    [InlineData(SecretAccessChoice.Always)]
    public async Task ScriptWritten_AnAllowedScriptSavedByInvoklet_KeepsItAllowed(SecretAccessChoice choice)
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = choice };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);
        var baseline = fixture.FileContents!;
        fixture.FileContents = SecretAccessGateFixture.HashOf([1, 2, 3]);

        // Act
        sut.ScriptWritten(fixture.ScriptPath, baseline, fixture.FileContents);
        var allowed = await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.Single(fixture.Asked);
    }

    [Fact]
    public async Task ScriptWritten_AWritableScriptSavedByInvoklet_KeepsWriteAccess()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        var sut = fixture.CreateSut();
        var creation = fixture.Request("db", isSave: true);
        await sut.MayAccessAsync(creation, CancellationToken.None);
        sut.SecretCreated(creation);
        var baseline = fixture.FileContents!;
        fixture.FileContents = SecretAccessGateFixture.HashOf([1, 2, 3]);

        // Act
        sut.ScriptWritten(fixture.ScriptPath, baseline, fixture.FileContents);
        var allowed = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Replace), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.Empty(fixture.ChangesAsked);
    }

    [Theory]
    [InlineData(SecretAccessChoice.Once, false)]
    [InlineData(SecretAccessChoice.Always, false)]
    [InlineData(SecretAccessChoice.Once, true)]
    [InlineData(SecretAccessChoice.Always, true)]
    public async Task ScriptWritten_AfterReloadingAnExternalReplacement_RequiresPermissionAgain(SecretAccessChoice choice, bool isWrite)
    {
        var fixture = new SecretAccessGateFixture { Answer = choice };
        var sut = fixture.CreateSut();
        var request = fixture.Request(isSave: isWrite, change: isWrite ? SecretChange.Replace : SecretChange.None);
        await sut.MayAccessAsync(request, CancellationToken.None);
        var externalBaseline = SecretAccessGateFixture.HashOf([4, 5, 6]);
        fixture.FileContents = SecretAccessGateFixture.HashOf([4, 5, 6, 7]);
        fixture.Answer = SecretAccessChoice.Deny;

        sut.ScriptWritten(fixture.ScriptPath, externalBaseline, fixture.FileContents);
        var allowed = await sut.MayAccessAsync(fixture.Request(isSave: isWrite, change: request.Change), CancellationToken.None);

        Assert.False(allowed);
        Assert.Equal(2, fixture.Asked.Count);
        Assert.Empty(fixture.ChangesAsked);
    }

    // An earlier version kept the path only: such a script is asked about once more, and its contents are kept then.
    [Fact]
    public async Task MayAccessAsync_AScriptAllowedWithoutItsContents_AsksAgain()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        fixture.Settings.AllowedScripts.Add(fixture.ScriptPath);
        var sut = fixture.CreateSut();

        // Act
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Assert
        Assert.Single(fixture.Asked);
        Assert.Equal("AAAA", fixture.Settings.AllowedScriptHashes[fixture.ScriptPath]);
    }

    // A script allowed before may still not wipe what another script needs: replacing a kept secret is asked about that once.
    [Fact]
    public async Task MayAccessAsync_AnAllowedScriptApprovesAReplacement_RemembersWriteAccessForRemoval()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Replace), CancellationToken.None);
        var removalAllowed = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Remove), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.True(removalAllowed);
        Assert.Equal([("report.inv", "db", false)], fixture.ChangesAsked);
        Assert.Equal([Path.GetFullPath(fixture.ScriptPath)], fixture.Settings.WritableScripts);
    }

    [Fact]
    public async Task SecretCreated_AReadAllowedScript_KeepsWriteAccess()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Act
        var creation = fixture.Request("db", isSave: true);
        await sut.MayAccessAsync(creation, CancellationToken.None);
        sut.SecretCreated(creation);
        var replaced = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Replace), CancellationToken.None);

        // Assert
        Assert.True(replaced);
        Assert.Empty(fixture.ChangesAsked);
        Assert.Equal([Path.GetFullPath(fixture.ScriptPath)], fixture.Settings.WritableScripts);
    }

    [Fact]
    public async Task MayAccessAsync_AnUncommittedCreation_DoesNotGrantWriteAccess()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { AllowChange = false };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request("db", isSave: true), CancellationToken.None);

        // Act
        var replacement = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Replace), CancellationToken.None);

        // Assert
        Assert.False(replacement);
        Assert.Empty(fixture.Settings.WritableScripts);
    }

    [Fact]
    public async Task MayAccessAsync_TheSourceChangesWhileAsking_KeepsOnlyTheRequestVersion()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { OpenQuestion = new TaskCompletionSource<SecretAccessChoice>() };
        var sut = fixture.CreateSut();
        var request = fixture.Request();
        var approval = sut.MayAccessAsync(request, CancellationToken.None);
        fixture.FileContents = "BBBB";

        // Act
        fixture.OpenQuestion.SetResult(SecretAccessChoice.Always);
        var allowed = await approval;

        // Assert
        Assert.True(allowed);
        Assert.Equal(request.ScriptFingerprint, fixture.Settings.AllowedScriptHashes[fixture.ScriptPath]);
    }

    [Fact]
    public async Task MayAccessAsync_AWritableScriptChangedOutsideInvoklet_AsksForAccessAndWriteAgain()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        var sut = fixture.CreateSut();
        var creation = fixture.Request("db", isSave: true);
        await sut.MayAccessAsync(creation, CancellationToken.None);
        sut.SecretCreated(creation);
        fixture.FileContents = "BBBB";

        // Act
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);
        var replaced = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Replace), CancellationToken.None);

        // Assert
        Assert.True(replaced);
        Assert.Equal(2, fixture.Asked.Count);
        Assert.Single(fixture.ChangesAsked);
        Assert.Equal([Path.GetFullPath(fixture.ScriptPath)], fixture.Settings.WritableScripts);
    }

    [Fact]
    public async Task MayAccessAsync_SessionWritePermissionAndExternalChange_AsksForWriteAgain()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Once };
        var sut = fixture.CreateSut();
        var creation = fixture.Request("db", isSave: true);
        await sut.MayAccessAsync(creation, CancellationToken.None);
        sut.SecretCreated(creation);
        await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Replace), CancellationToken.None);
        fixture.FileContents = "BBBB";

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Replace), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.Equal(2, fixture.Asked.Count);
        Assert.Empty(fixture.ChangesAsked);
    }

    // Write access allowed once for the old contents, then kept in the settings for the new ones: the kept one counts.
    [Fact]
    public async Task MayAccessAsync_AStaleSessionWriteAndAKeptOne_DoesNotAskAboutTheChange()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Once };
        var sut = fixture.CreateSut();
        var creation = fixture.Request("db", isSave: true);
        await sut.MayAccessAsync(creation, CancellationToken.None);
        sut.SecretCreated(creation);
        fixture.FileContents = "BBBB";
        var path = Path.GetFullPath(fixture.ScriptPath);
        fixture.Settings.AllowedScripts.Add(path);
        fixture.Settings.AllowedScriptHashes[path] = "BBBB";
        fixture.Settings.WritableScripts.Add(path);
        fixture.ChangesAsked.Clear();

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Replace), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.Empty(fixture.ChangesAsked);
    }

    [Fact]
    public async Task MayAccessAsync_ARemovalTheUserRefuses_IsNotAllowed()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always, AllowChange = false };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Remove), CancellationToken.None);

        // Assert
        Assert.False(allowed);
        Assert.Equal([("report.inv", "db", true)], fixture.ChangesAsked);
        Assert.Empty(fixture.Settings.WritableScripts);
    }

    // The first question already says the script wants to change the secret: it isn't asked twice in a row.
    [Fact]
    public async Task MayAccessAsync_AScriptAskedAboutJustNow_IsNotAskedAboutTheChangeToo()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Once };
        var sut = fixture.CreateSut();

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request("db", isSave: true, change: SecretChange.Replace), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.Empty(fixture.ChangesAsked);
    }

    // Always is kept only in the settings: taking it away there (the Secret Store window) makes the next request ask again at once.
    [Fact]
    public async Task MayAccessAsync_AlwaysTakenAwayInTheSettings_AsksAgain()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);
        fixture.Settings.AllowedScripts.Clear();

        // Act
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Assert
        Assert.Equal(2, fixture.Asked.Count);
    }

    // The script was stopped while the question was open: whatever the dialog then says, the script gets no secret and nothing is kept.
    [Fact]
    public async Task MayAccessAsync_TheRunStoppedDuringTheQuestion_RefusesAndKeepsNothing()
    {
        // Arrange
        using var stopped = new CancellationTokenSource();
        var fixture = new SecretAccessGateFixture { StoppedWhileAsking = stopped };
        var sut = fixture.CreateSut();

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request(), stopped.Token);

        // Assert
        Assert.False(allowed);
        Assert.Empty(fixture.Settings.AllowedScripts);
        fixture.Preferences.Verify(p => p.Save(), Times.Never);
    }

    [Fact]
    public async Task MayAccessAsync_AllowedOnce_AsksNoMoreWhileInvokletRunsAndSavesNothing()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Once };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.Single(fixture.Asked);
        Assert.Empty(fixture.Settings.AllowedScripts);
        fixture.Preferences.Verify(p => p.Save(), Times.Never);
    }

    // Once lasts as long as this Invoklet: a new one (a new gate) asks again.
    [Fact]
    public async Task MayAccessAsync_AllowedOnceByAnEarlierInvoklet_AsksAgain()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Once };
        await fixture.CreateSut().MayAccessAsync(fixture.Request(), CancellationToken.None);
        var sut = fixture.CreateSut();

        // Act
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Assert
        Assert.Equal(2, fixture.Asked.Count);
    }

    [Fact]
    public async Task MayAccessAsync_Denied_RefusesAndAsksAgainNextTime()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Deny };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        // Assert
        Assert.False(allowed);
        Assert.Equal(2, fixture.Asked.Count);
    }

    // An unsaved script has no file to remember: Always Allow lasts for its run, and nothing is saved.
    [Fact]
    public async Task MayAccessAsync_AnUnsavedScriptAlwaysAllowed_AllowsTheSameRunWithoutSaving()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        var sut = fixture.CreateSut();
        await sut.MayAccessAsync(fixture.Request(unsaved: true), CancellationToken.None);

        // Act
        var allowed = await sut.MayAccessAsync(fixture.Request(unsaved: true), CancellationToken.None);

        // Assert
        Assert.True(allowed);
        Assert.Equal([("an unsaved script", "billing", false)], fixture.Asked);
        Assert.Empty(fixture.Settings.AllowedScripts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MayAccessAsync_AnAllowedUnsavedRun_DoesNotGrantAnotherRunAccess(bool isSave)
    {
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Once };
        var sut = fixture.CreateSut();
        var first = fixture.Request(isSave: isSave, unsaved: true);
        var second = first with { RunIdentity = new object() };
        Assert.True(await sut.MayAccessAsync(first, CancellationToken.None));
        fixture.Answer = SecretAccessChoice.Deny;

        var allowed = await sut.MayAccessAsync(second, CancellationToken.None);

        Assert.False(allowed);
        Assert.Equal(2, fixture.Asked.Count);
    }

    [Fact]
    public async Task MayAccessAsync_AnExternalEditAfterAllowOnce_AsksAgain()
    {
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Once };
        var sut = fixture.CreateSut();
        Assert.True(await sut.MayAccessAsync(fixture.Request(), CancellationToken.None));
        fixture.FileContents = "BBBB";
        fixture.Answer = SecretAccessChoice.Deny;

        var allowed = await sut.MayAccessAsync(fixture.Request(), CancellationToken.None);

        Assert.False(allowed);
        Assert.Equal(2, fixture.Asked.Count);
    }

    // Two requests while the question is open (a script asking for two secrets, two runs at once) get one question.
    [Fact]
    public async Task MayAccessAsync_TwoRequestsWhileTheQuestionIsOpen_AsksOnceForBoth()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { OpenQuestion = new TaskCompletionSource<SecretAccessChoice>() };
        var sut = fixture.CreateSut();

        // Act
        var first = sut.MayAccessAsync(fixture.Request("a"), CancellationToken.None);
        var second = sut.MayAccessAsync(fixture.Request("b"), CancellationToken.None);
        fixture.OpenQuestion.SetResult(SecretAccessChoice.Once);
        var results = await Task.WhenAll(first, second);

        // Assert
        Assert.All(results, Assert.True);
        Assert.Single(fixture.Asked);
    }

    // A script's request arrives on a thread of the pool; the question is a dialog, which belongs on the UI thread.
    [Fact]
    public async Task MayAccessOnUiThreadAsync_ARequestFromAnotherThread_AsksOnTheUiThread()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { Answer = SecretAccessChoice.Always };
        var sut = fixture.CreateSut();

        // Act
        var allowed = sut.MayAccessOnUiThreadAsync(fixture.Request(isSave: true), CancellationToken.None);
        var askedBeforeTheUiThreadRan = fixture.Asked.Count;
        fixture.Dispatcher.RunPosted();

        // Assert
        Assert.Equal(0, askedBeforeTheUiThreadRan);
        Assert.True(await allowed);
        Assert.True(fixture.AskedOnUiThread);
    }

    // Saving Always Allow tells the windows, which update their menus: it must be on the UI thread even when the dialog's answer
    // comes from elsewhere. Saving from the pool threw, and the script was refused although the user had allowed it.
    [Fact]
    public async Task MayAccessOnUiThreadAsync_AnswerFromAnotherThread_SavesOnTheUiThread()
    {
        // Arrange
        var fixture = new SecretAccessGateFixture { OpenQuestion = new TaskCompletionSource<SecretAccessChoice>() };
        var sut = fixture.CreateSut();
        var allowed = sut.MayAccessOnUiThreadAsync(fixture.Request(isSave: true), CancellationToken.None);
        fixture.Dispatcher.RunPosted(); // the question is open

        // Act
        fixture.OpenQuestion.SetResult(SecretAccessChoice.Always);
        fixture.Dispatcher.RunPosted();

        // Assert
        Assert.True(await allowed);
        Assert.True(fixture.SavedOnUiThread);
        Assert.Single(fixture.Settings.AllowedScripts);
    }
}
