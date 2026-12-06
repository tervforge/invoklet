using Avalonia.Headless.XUnit;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Format.MdRun;
using Invoklet.Runtime.UI.Tests.App.UserControls.Fixtures;
using Moq;
using Xunit;

namespace Invoklet.Runtime.UI.Tests.App.UserControls;

public sealed class EditorTabArgumentContractTests
{
    [AvaloniaFact]
    public void OnDependenciesEdited_NewArgument_HandsItsContractToTheEditorServices()
    {
        // Arrange
        var fixture = new EditorTabArgumentContractFixture();
        using var sut = fixture.CreateSut();
        sut.State.MdRunDocument = EditorTabArgumentContractFixture.CreateDocumentWithArgument("env");
        fixture.IntelliSense.Invocations.Clear();

        // Act
        sut.OnDependenciesEdited();

        // Assert
        fixture.IntelliSense.Verify(s => s.UpdateArgumentContract(It.Is<MdRunArgumentContract>(c =>
            c.Members.Count == 1 && c.Members[0].Name == "env")), Times.Once);
    }
}
