using Invoklet.Contracts.Models;
using Invoklet.Services;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class RunStatusTextTests
{
    [Theory]
    [InlineData(RunStage.Compiling, null, "Compiling…")]
    [InlineData(RunStage.ReadingConnectionSchemas, "Northwind", "Reading connection schemas (Northwind)…")]
    [InlineData(RunStage.Running, "ignored", "Process")]
    public void Stage_WithOrWithoutDetail_NamesTheStage(RunStage stage, string? detail, string expected)
    {
        // Arrange, Act
        var text = RunStatusText.Stage(stage, detail);

        // Assert
        Assert.Equal(expected, text);
    }

    [Theory]
    [InlineData(RunStage.RestoringPackages, "Package restore failed")]
    [InlineData(RunStage.GeneratingConnections, "Connection contract failed")]
    [InlineData(RunStage.Compiling, "Compilation failed")]
    [InlineData(null, "Compilation failed")]
    public void Failure_CompileFailed_NamesTheStageThatFailedWithoutAMessage(RunStage? stage, string expected)
    {
        // Arrange, Act
        var failure = RunStatusText.Failure(RunResult.CompilationFailed, selection: false, stage);

        // Assert
        Assert.Equal((null, expected), failure);
    }

    [Fact]
    public void Failure_SelectionCompileFailed_ExplainsWhatASelectionCanSee()
    {
        // Arrange, Act
        var (message, status) = RunStatusText.Failure(RunResult.CompilationFailed, selection: true, RunStage.Compiling);

        // Assert
        Assert.StartsWith("Execute Selection compiles only the selected statements", message);
        Assert.Equal("Compilation failed", status);
    }

    [Fact]
    public void Failure_NonZeroExit_GivesTheExitCode()
    {
        // Arrange, Act
        var failure = RunStatusText.Failure(RunResult.Exited(3), selection: false, RunStage.Running);

        // Assert
        Assert.Equal(("Process exited with code 3.", "Exit code 3"), failure);
    }
}
