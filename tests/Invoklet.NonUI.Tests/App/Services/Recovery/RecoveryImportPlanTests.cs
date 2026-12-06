using Invoklet.Services.Recovery;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services.Recovery;

public sealed class RecoveryImportPlanTests
{
    private static RecoveryImport Import(params RecoveryTab[] tabs) => new("other", 1, tabs);

    private static RecoveryTab Draft(string? path) => new() { FilePath = path, EditorText = "x", BaselineKnown = true };

    [Fact]
    public void For_NoDrafts_OpensNothingAndSaysNothing()
    {
        // Arrange, Act
        var plan = RecoveryImportPlan.For([Import()], _ => false);

        // Assert
        Assert.Empty(plan.Tabs);
        Assert.Null(plan.Notice);
    }

    [Fact]
    public void For_DraftOfAFileNotOpenHere_ReopensTheFileWithItsBaseline()
    {
        // Arrange
        var draft = Draft("a.inv");

        // Act
        var plan = RecoveryImportPlan.For([Import(draft)], _ => false);

        // Assert
        Assert.Same(draft, Assert.Single(plan.Tabs));
        Assert.Equal("Restored 1 unsaved draft from another Invoklet window.", plan.Notice);
    }

    [Fact]
    public void For_DraftOfAFileAlreadyOpen_BecomesAnUntitledCopyThatNamesTheFile()
    {
        // Arrange
        var draft = Draft("a.inv");

        // Act
        var plan = RecoveryImportPlan.For([Import(draft)], path => path == "a.inv");

        // Assert
        var copy = Assert.Single(plan.Tabs);
        Assert.Null(copy.FilePath);
        Assert.Equal("a.inv", copy.OriginalPath);
        Assert.Equal("a (from another window)", copy.Title);
        Assert.True(copy.IsDirty);
        Assert.False(copy.BaselineKnown);
        Assert.EndsWith("so it is an untitled copy that names the file.", plan.Notice);
    }

    [Fact]
    public void For_TwoDraftsOfTheSameFile_KeepsTheFirstAndCopiesTheSecond()
    {
        // Arrange, Act
        var plan = RecoveryImportPlan.For([Import(Draft("a.inv")), Import(Draft("a.inv"), Draft(null))], _ => false);

        // Assert
        Assert.Equal(["a.inv", null, null], plan.Tabs.Select(t => t.FilePath));
        Assert.Equal("a.inv", plan.Tabs[1].OriginalPath);
        Assert.True(plan.Tabs[2].IsDirty);
        Assert.Equal("Restored 3 unsaved drafts from other Invoklet windows. Its file was already open here, so it is an untitled copy that names the file.",
            plan.Notice);
    }
}
