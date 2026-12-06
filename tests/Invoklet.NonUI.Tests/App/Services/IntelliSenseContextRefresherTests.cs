using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class IntelliSenseContextRefresherTests
{
    [Fact]
    public async Task Refresh_AppliesTheRequestWithTheConnectionsCode()
    {
        // Arrange
        var fixture = new IntelliSenseContextRefresherFixture();
        using var sut = fixture.CreateSut();
        var connections = IntelliSenseContextRefresherFixture.CreateConnections();

        // Act
        sut.Refresh(IntelliSenseContextRefresherFixture.CreateRequest("a.dll"), () => connections, reanalyze: false, fixture.AnalyzeAgain);
        await sut.Completion;

        // Assert
        var applied = Assert.Single(fixture.Applied);
        Assert.Equal(["a.dll"], applied.References);
        Assert.Same(connections, applied.Connections);
        Assert.Equal(0, fixture.Analyses);
        Assert.Equal(0, fixture.UiCalls);
    }

    [Fact]
    public async Task Refresh_AskedToReanalyze_AnalyzesTheTextOnceOnTheUiThread()
    {
        // Arrange
        var fixture = new IntelliSenseContextRefresherFixture();
        using var sut = fixture.CreateSut();

        // Act
        sut.Refresh(IntelliSenseContextRefresherFixture.CreateRequest("a.dll"), () => null, reanalyze: true, fixture.AnalyzeAgain);
        await sut.Completion;
        sut.Refresh(IntelliSenseContextRefresherFixture.CreateRequest("a.dll"), () => null, reanalyze: false, fixture.AnalyzeAgain);
        await sut.Completion;

        // Assert
        Assert.Equal(1, fixture.Analyses);
        Assert.Equal(1, fixture.UiCalls);
    }

    [Fact]
    public async Task Refresh_OvertakenByANewerOne_CancelsTheOlderAndAppliesOnlyTheNewest()
    {
        // Arrange
        var fixture = new IntelliSenseContextRefresherFixture();
        using var sut = fixture.CreateSut();
        var held = fixture.HoldApplying();
        sut.Refresh(IntelliSenseContextRefresherFixture.CreateRequest("old.dll"), () => null, reanalyze: true, fixture.AnalyzeAgain);
        var older = sut.Completion;

        // Act
        sut.Refresh(IntelliSenseContextRefresherFixture.CreateRequest("new.dll"), () => null, reanalyze: false, fixture.AnalyzeAgain);
        var newer = sut.Completion;
        held.SetResult();
        await Task.WhenAll(older, newer);

        // Assert
        Assert.Equal(["new.dll"], Assert.Single(fixture.Applied).References);
        Assert.Equal(1, fixture.Analyses);
    }

    [Fact]
    public async Task Dispose_DuringARefresh_AppliesNothingAndDoesNotAnalyze()
    {
        // Arrange
        var fixture = new IntelliSenseContextRefresherFixture();
        var sut = fixture.CreateSut();
        var held = fixture.HoldApplying();
        sut.Refresh(IntelliSenseContextRefresherFixture.CreateRequest("a.dll"), () => null, reanalyze: true, fixture.AnalyzeAgain);

        // Act
        sut.Dispose();
        held.SetResult();
        await sut.Completion;

        // Assert
        Assert.Empty(fixture.Applied);
        Assert.Equal(0, fixture.Analyses);
    }

    [Fact]
    public async Task Refresh_EditorServicesFail_ReportsAWarningAndCompletes()
    {
        // Arrange
        var fixture = new IntelliSenseContextRefresherFixture();
        var error = new InvalidOperationException("no references");
        fixture.SetupApplyFailure(error);
        using var sut = fixture.CreateSut();

        // Act
        sut.Refresh(IntelliSenseContextRefresherFixture.CreateRequest("a.dll"), () => null, reanalyze: true, fixture.AnalyzeAgain);
        await sut.Completion;

        // Assert
        Assert.Equal(0, fixture.Analyses);
        fixture.Logger.Verify(l => l.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), error,
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
