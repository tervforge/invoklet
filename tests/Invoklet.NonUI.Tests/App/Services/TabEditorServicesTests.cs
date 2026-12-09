using Invoklet.Contracts.IntelliSense;
using Invoklet.Format.MdRun;
using Invoklet.NonUI.Tests.App.Services.Fixtures;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class TabEditorServicesTests
{
    [Fact]
    public async Task CreateAsync_ALanguageWithServices_ReturnsThem()
    {
        // Arrange
        var fixture = new TabEditorServicesFixture();
        fixture.CSharpCreates(Task.FromResult<IIntelliSenseService?>(fixture.Services.Object));
        var sut = fixture.CreateSut();

        // Act
        var services = await sut.CreateAsync(MdRunLanguage.CSharp, CancellationToken.None);

        // Assert
        Assert.Same(fixture.Services.Object, services);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(MdRunLanguage.Unknown)]
    public async Task CreateAsync_NoKnownLanguage_AsksForNothing(MdRunLanguage? language)
    {
        // Arrange
        var fixture = new TabEditorServicesFixture();
        var sut = fixture.CreateSut();

        // Act
        var services = await sut.CreateAsync(language, CancellationToken.None);

        // Assert
        Assert.Null(services);
        fixture.Registry.Verify(registry => registry.CreateIntelliSenseAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_TheCreationFails_OpensWithout()
    {
        // Arrange
        var fixture = new TabEditorServicesFixture();
        fixture.CSharpCreates(Task.FromException<IIntelliSenseService?>(new InvalidOperationException("No SDK.")));
        var sut = fixture.CreateSut();

        // Act
        var services = await sut.CreateAsync(MdRunLanguage.CSharp, CancellationToken.None);

        // Assert
        Assert.Null(services);
    }

    [Fact]
    public async Task CreateAsync_NotReadyInTime_OpensWithoutAndDisposesWhatArrivesLater()
    {
        // Arrange
        var fixture = new TabEditorServicesFixture();
        var creation = new TaskCompletionSource<IIntelliSenseService?>();
        fixture.CSharpCreates(creation.Task);
        var sut = fixture.CreateSut(TimeSpan.Zero);
        var services = await sut.CreateAsync(MdRunLanguage.CSharp, CancellationToken.None);

        // Act
        creation.SetResult(fixture.Services.Object);

        // Assert
        Assert.Null(services);
        fixture.Services.Verify(item => item.Dispose(), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_TheTabClosesWhileWaiting_OpensWithout()
    {
        // Arrange
        var fixture = new TabEditorServicesFixture();
        fixture.CSharpCreates(new TaskCompletionSource<IIntelliSenseService?>().Task);
        using var closed = new CancellationTokenSource();
        await closed.CancelAsync();
        var sut = fixture.CreateSut();

        // Act
        var services = await sut.CreateAsync(MdRunLanguage.CSharp, closed.Token);

        // Assert
        Assert.Null(services);
    }
}
