using Invoklet.NonUI.Tests.App.Windows.Models.Fixtures;
using Invoklet.Services.Connections;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Windows.Models;

public sealed class ConnectionsWindowViewModelGroupingTests
{
    [Fact]
    public void Save_ReadableGroups_SavesTheGroupsAfterTheList()
    {
        // Arrange
        var fixture = new ConnectionsWindowViewModelGroupingFixture();
        var sut = fixture.CreateSut();

        // Act
        var saved = sut.Save();

        // Assert
        Assert.True(saved);
        fixture.Groups.Verify(g => g.Save(It.IsAny<ConnectionGroupingSnapshot>()), Times.Once);
    }

    [Fact]
    public void Save_UnreadableGroups_SavesTheListAndLeavesTheGroupsUnchanged()
    {
        // Arrange
        var fixture = new ConnectionsWindowViewModelGroupingFixture();
        fixture.SetupUnreadableGroups();
        var sut = fixture.CreateSut();

        // Act
        var saved = sut.Save();

        // Assert
        Assert.True(saved);
        fixture.Store.Verify(s => s.Save(It.IsAny<IReadOnlyList<Invoklet.Format.MdRun.MdRunConnection>>(), "1"), Times.Once);
        fixture.Groups.Verify(g => g.Save(It.IsAny<ConnectionGroupingSnapshot>()), Times.Never);
    }
}
