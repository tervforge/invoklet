using Invoklet.Contracts;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Services;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class TabEditorServicesFixture
{
    public Mock<ILanguageHostRegistry> Registry { get; } = new();
    public Mock<IIntelliSenseService> Services { get; } = new();

    public TabEditorServices CreateSut(TimeSpan? timeout = null) =>
        new(Registry.Object, logger: null) { Timeout = timeout ?? TimeSpan.FromMinutes(1) };

    /// <summary>The C# services come from <paramref name="creation"/>.</summary>
    public void CSharpCreates(Task<IIntelliSenseService?> creation) =>
        Registry.Setup(registry => registry.CreateIntelliSenseAsync("csharp", It.IsAny<CancellationToken>())).Returns(creation);
}
