using Invoklet.Languages.DotnetCommon;
using Invoklet.Services;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class AssemblySearchIndexFixture
{
    public const string First = "First.dll";
    public const string Second = "Second.dll";

    public Mock<IAssemblyBrowser> Browser { get; } = new();

    public AssemblySearchIndexFixture()
    {
        Browser.Setup(b => b.BuildSearchIndex(First)).Returns([CreateEntry("Alpha", First)]);
        Browser.Setup(b => b.BuildSearchIndex(Second)).Returns([CreateEntry("Beta", Second)]);
    }

    public AssemblySearchIndex CreateSut() => new(() => Browser.Object);

    public static AssemblySearchEntry CreateEntry(string typeName, string assemblyPath)
    {
        var type = new AssemblyTypeEntry("Sample", typeName, "Sample." + typeName, AssemblyPath: assemblyPath);
        return new AssemblySearchEntry(typeName, "Sample", type.FullTypeName, type, null, assemblyPath);
    }
}
