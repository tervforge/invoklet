using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Invoklet.Services;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class AssemblySearchIndexTests
{
    [Fact]
    public async Task SearchAsync_SecondSearch_ReusesTheIndexesBuiltByTheFirst()
    {
        // Arrange
        var fixture = new AssemblySearchIndexFixture();
        var sut = fixture.CreateSut();
        string[] paths = [AssemblySearchIndexFixture.First, AssemblySearchIndexFixture.Second];
        await sut.SearchAsync(paths, "Alpha", 10, TestContext.Current.CancellationToken);

        // Act
        var hits = await sut.SearchAsync(paths, "Beta", 10, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Beta", Assert.Single(hits).Name);
        fixture.Browser.Verify(b => b.BuildSearchIndex(AssemblySearchIndexFixture.First), Times.Once);
        fixture.Browser.Verify(b => b.BuildSearchIndex(AssemblySearchIndexFixture.Second), Times.Once);
    }

    [Fact]
    public async Task SearchAsync_IndexBuildFails_RethrowsAndBuildsItAgainNextTime()
    {
        // Arrange
        var fixture = new AssemblySearchIndexFixture();
        fixture.Browser.SetupSequence(b => b.BuildSearchIndex(AssemblySearchIndexFixture.First))
            .Throws(new InvalidOperationException("locked"))
            .Returns([AssemblySearchIndexFixture.CreateEntry("Alpha", AssemblySearchIndexFixture.First)]);
        var sut = fixture.CreateSut();
        string[] paths = [AssemblySearchIndexFixture.First];

        // Act
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.SearchAsync(paths, "Alpha", 10, TestContext.Current.CancellationToken));
        var hits = await sut.SearchAsync(paths, "Alpha", 10, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("locked", failure.Message);
        Assert.Single(hits);
        fixture.Browser.Verify(b => b.BuildSearchIndex(AssemblySearchIndexFixture.First), Times.Exactly(2));
    }

    [Fact]
    public async Task Retain_AssemblyNoLongerLoaded_BuildsItsIndexAgainWhenItComesBack()
    {
        // Arrange
        var fixture = new AssemblySearchIndexFixture();
        var sut = fixture.CreateSut();
        string[] paths = [AssemblySearchIndexFixture.First, AssemblySearchIndexFixture.Second];
        await sut.SearchAsync(paths, "Alpha", 10, TestContext.Current.CancellationToken);

        // Act
        sut.Retain(path => path == AssemblySearchIndexFixture.Second);
        await sut.SearchAsync(paths, "Alpha", 10, TestContext.Current.CancellationToken);

        // Assert
        fixture.Browser.Verify(b => b.BuildSearchIndex(AssemblySearchIndexFixture.First), Times.Exactly(2));
        fixture.Browser.Verify(b => b.BuildSearchIndex(AssemblySearchIndexFixture.Second), Times.Once);
    }

    [Theory]
    [InlineData(0, 200, "No results")]
    [InlineData(1, 200, "1 result")]
    [InlineData(5, 200, "5 results")]
    [InlineData(201, 200, "First 200 results")]
    public void DescribeCount_Count_GivesTheStatusLine(int count, int limit, string expected)
    {
        // Arrange, Act
        var text = AssemblySearchIndex.DescribeCount(count, limit);

        // Assert
        Assert.Equal(expected, text);
    }
}
