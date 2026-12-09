using Invoklet.Services;
using Invoklet.Services.Recovery;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Recovery.Fixtures;

internal sealed class DraftRecoveryFixture
{
    public Mock<IDraftWorkspace> Workspace { get; } = new();
    public Mock<IRecoveryStore> Store { get; } = new();
    public Mock<ISessionRecoveryCoordinator> Coordinator { get; } = new();
    public Mock<IWindowService> Windows { get; } = new();

    public DraftRecoveryFixture()
    {
        Coordinator.Setup(item => item.LoadAsync()).ReturnsAsync(new LoadedRecoverySession(null, [], null));
        Workspace.Setup(item => item.WaitForPendingWorkAsync(It.IsAny<object?>())).ReturnsAsync([]);
    }

    public DraftRecovery CreateSut(bool enabled = true) =>
        new(Workspace.Object, Store.Object, Coordinator.Object, enabled, Windows.Object, NullLogger.Instance);

    /// <summary>An open tab whose draft is <paramref name="draft"/>.</summary>
    public DraftTab Open(RecoveryTab draft, bool dirty = false, string name = "Query 1.inv")
    {
        var tab = new DraftTab(new object(), name, dirty);
        Workspace.Setup(item => item.Capture(tab)).Returns(draft);
        return tab;
    }

    public static RecoveryTab Draft(bool dirty = true) => new() { EditorText = "Console.WriteLine(1);", IsDirty = dirty };
}
