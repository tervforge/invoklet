using Invoklet.Contracts.Connections;
using Invoklet.Secrets;
using Invoklet.Services.Connections;
using Invoklet.Windows.Models;
using Moq;

namespace Invoklet.NonUI.Tests.App.Windows.Models.Fixtures;

// An empty connection list whose groups are kept by a mocked store, so a test sees whether saving writes them.
internal sealed class ConnectionsWindowViewModelGroupingFixture
{
    public Mock<IConnectionStore> Store { get; } = new();

    public Mock<ISecretStore> Secrets { get; } = new();

    public Mock<IConnectionGroupingStore> Groups { get; } = new();

    public ConnectionsWindowViewModelGroupingFixture()
    {
        Store.Setup(s => s.FilePath).Returns("/data/connections.json");
        Store.Setup(s => s.LoadSnapshot()).Returns(new ConnectionStoreSnapshot([], "1"));
        Store.Setup(s => s.Save(It.IsAny<IReadOnlyList<Invoklet.Format.MdRun.MdRunConnection>>(), "1")).Returns("2");
        Secrets.As<ISecretNames>().Setup(n => n.LoadNames()).Returns([]);
        Groups.Setup(g => g.Load()).Returns(new ConnectionGroupingModel().Snapshot());
    }

    public void SetupUnreadableGroups() =>
        Groups.Setup(g => g.Load()).Throws(new InvalidDataException("The connection groups file is damaged."));

    public ConnectionsWindowViewModel CreateSut() =>
        new(Store.Object, new ConnectionDriverRegistry(), Secrets.Object, groupStore: Groups.Object);
}
