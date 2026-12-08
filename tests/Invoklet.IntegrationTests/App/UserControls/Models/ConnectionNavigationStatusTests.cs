using Invoklet.UserControls.Models;
using Xunit;
using static Invoklet.IntegrationTests.ConnectionNavigationStatusFixture;

namespace Invoklet.IntegrationTests;

// The state of a connection row as the reads of its contract go: loading, a problem, ready, and out of date.
public sealed class ConnectionNavigationStatusTests
{
    [Fact]
    public async Task RefreshAsync_MissingSecretOrVariable_IsAProblemWithoutReadingAnyValue()
    {
        // Arrange
        using var fixture = new ConnectionNavigationStatusFixture();
        var sut = fixture.CreateSut(
            Http("known", "Bearer ${secret:token}"),
            Http("unknown", "Bearer ${secret:nope}"),
            Http("variable", "Bearer ${env:INVOKLET_TEST_SURELY_UNSET_VARIABLE}"));

        // Act
        await sut.RefreshAsync();

        // Assert
        Assert.Equal(ConnectionRowState.Ready, sut.Find("known", isConnection: true)!.Status.State);
        Assert.Equal("The Secret Store has no secret named 'nope'. Add it in Tools → Secret Store.", sut.Find("unknown", isConnection: true)!.Problem);
        Assert.Equal("The environment variable 'INVOKLET_TEST_SURELY_UNSET_VARIABLE' is not set.", sut.Find("variable", isConnection: true)!.Problem);
    }

    [Fact]
    public async Task RefreshConnectionAsync_ContractBeingRead_ShowsTheRowAsLoading()
    {
        // Arrange
        using var fixture = new ConnectionNavigationStatusFixture();
        var sut = fixture.CreateSut(Contract("orders"));
        await sut.RefreshAsync();
        var row = sut.Find("orders", isConnection: true)!;

        // Act
        var refresh = sut.RefreshConnectionAsync(row);
        fixture.Threads.RunPosted();

        // Assert
        Assert.True(row.IsLoading);
        Assert.Contains("reading its contract", row.AccessibleName);
        fixture.Driver.Next.SetResult(new("done", [], ""));
        await refresh;
    }

    [Fact]
    public async Task RefreshConnectionAsync_ContractFails_ShowsWhyAsAProblem()
    {
        // Arrange
        using var fixture = new ConnectionNavigationStatusFixture();
        var sut = fixture.CreateSut(Contract("orders"));
        await sut.RefreshAsync();
        fixture.Driver.Fails("The server is down.");

        // Act
        await sut.RefreshConnectionAsync(sut.Find("orders", isConnection: true)!);
        fixture.Threads.RunPosted();

        // Assert
        Assert.Equal("Its contract couldn't be read: The server is down.", sut.Find("orders", isConnection: true)!.Problem);
    }

    [Fact]
    public async Task RefreshConnectionAsync_ContractReadAfterAFailure_IsReady()
    {
        // Arrange
        using var fixture = new ConnectionNavigationStatusFixture();
        var sut = fixture.CreateSut(Contract("orders"));
        await sut.RefreshAsync();
        var row = sut.Find("orders", isConnection: true)!;
        fixture.Driver.Fails("The server is down.");
        await sut.RefreshConnectionAsync(row);
        fixture.Driver.Reads("2 services");

        // Act
        await sut.RefreshConnectionAsync(row);
        fixture.Threads.RunPosted();

        // Assert
        Assert.Equal(ConnectionRowState.Ready, row.Status.State);
    }

    [Fact]
    public async Task RefreshConnectionAsync_RefreshFailsAfterARead_KeepsTheEarlierContractAsStale()
    {
        // Arrange
        using var fixture = new ConnectionNavigationStatusFixture();
        var sut = fixture.CreateSut(Contract("orders"));
        await sut.RefreshAsync();
        var row = sut.Find("orders", isConnection: true)!;
        fixture.Driver.Reads("2 services");
        await sut.RefreshConnectionAsync(row);
        fixture.Driver.Fails("Timed out.");

        // Act
        await sut.RefreshConnectionAsync(row);
        fixture.Threads.RunPosted();

        // Assert
        Assert.True(row.IsStale);
        Assert.Equal("Using the contract read earlier; the last refresh failed: Timed out.", row.StatusText);
        Assert.False(row.HasProblem); // the earlier contract still builds the script
    }

    [Fact]
    public async Task RefreshAllAsync_ContractFails_ShowsItsProblemAndLeavesTheOtherRowsReady()
    {
        // Arrange
        using var fixture = new ConnectionNavigationStatusFixture();
        var sut = fixture.CreateSut(Contract("orders"), Http("known", "Bearer ${secret:token}"));
        await sut.RefreshAsync();
        fixture.Driver.Fails("Unreachable.");

        // Act
        await sut.RefreshAllAsync();
        fixture.Threads.RunPosted();

        // Assert
        Assert.Equal("Its contract couldn't be read: Unreachable.", sut.Find("orders", isConnection: true)!.Problem);
        Assert.Equal(ConnectionRowState.Ready, sut.Find("known", isConnection: true)!.Status.State);
    }

    [Fact]
    public async Task RefreshConnectionAsync_SecondRefreshWhileReading_CancelsTheFirstWaitAndReadsOnce()
    {
        // Arrange
        using var fixture = new ConnectionNavigationStatusFixture();
        var sut = fixture.CreateSut(Contract("orders"));
        await sut.RefreshAsync();
        var row = sut.Find("orders", isConnection: true)!;
        var first = sut.RefreshConnectionAsync(row);
        await fixture.Driver.FetchStarted.Task;

        // Act
        // The second refresh cancels the first one's wait and waits for the same read: a schema
        // being read isn't read a second time (ConnectionSchemas.EnsureAsync).
        var second = sut.RefreshConnectionAsync(row);
        await first;
        fixture.Driver.Next.SetResult(new("current", [], ""));
        await second;
        fixture.Threads.RunPosted();

        // Assert
        Assert.Equal(ConnectionRowState.Ready, row.Status.State);
    }
}
