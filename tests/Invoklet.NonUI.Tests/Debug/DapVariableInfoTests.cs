using Invoklet.Debug;
using Invoklet.Debug.Protocol;
using Xunit;

namespace Invoklet.NonUI.Tests.Debug;

[Trait("Platform", "Independent")]
public sealed class DapVariableInfoTests
{
    [Fact]
    public void From_VariableWithChildren_KeepsItsReference()
    {
        // Arrange
        var variable = new Variable { name = "list", value = "Count = 2", type = "List<int>", variablesReference = 7 };

        // Act
        var info = DapVariableInfo.From(variable);

        // Assert
        Assert.Equal(("list", "Count = 2", "List<int>", true, 7), (info.Name, info.Value, info.TypeName, info.HasChildren, info.VariablesReference));
    }

    [Fact]
    public void From_BareVariable_IsEmptyStringsWithoutChildren()
    {
        // Arrange, Act
        var info = DapVariableInfo.From(new Variable());

        // Assert
        Assert.Equal(("", "", "", false), (info.Name, info.Value, info.TypeName, info.HasChildren));
    }

    [Fact]
    public void ScopeHeader_Scope_IsARowWithoutChildren()
    {
        // Arrange, Act
        var info = DapVariableInfo.ScopeHeader("Locals");

        // Assert
        Assert.Equal(("── Locals ──", "", false, 0), (info.Name, info.Value, info.HasChildren, info.VariablesReference));
    }
}
