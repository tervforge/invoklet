using System.Text.Json;
using Invoklet.Debug;
using Xunit;

namespace Invoklet.NonUI.Tests.Debug;

[Trait("Platform", "Independent")]
public sealed class DapExceptionFiltersTests
{
    [Fact]
    public void Select_AllDeclared_AsksForAll()
    {
        // Arrange, Act
        var filters = DapExceptionFilters.Select(["all", "unhandled"], breakOnAll: true, breakOnUncaught: true, out var warning);

        // Assert
        Assert.Equal(["all"], filters);
        Assert.Null(warning);
    }

    [Fact]
    public void Select_AllNotDeclared_FallsBackToUncaughtWithAWarning()
    {
        // Arrange, Act
        var filters = DapExceptionFilters.Select(["user-unhandled"], breakOnAll: true, breakOnUncaught: false, out var warning);

        // Assert
        Assert.Equal(["user-unhandled"], filters);
        Assert.Equal("The debugger doesn't support breaking on all exceptions; breaking on 'user-unhandled' exceptions instead.", warning);
    }

    [Fact]
    public void Select_UncaughtNotDeclared_DisablesExceptionBreaking()
    {
        // Arrange, Act
        var filters = DapExceptionFilters.Select([], breakOnAll: false, breakOnUncaught: true, out var warning);

        // Assert
        Assert.Empty(filters);
        Assert.Equal("The debugger doesn't support breaking on uncaught exceptions; exception breakpoints are disabled (declared filters: none).",
            warning);
    }

    [Fact]
    public void Select_NothingAsked_IsNoFilterAndNoWarning()
    {
        // Arrange, Act
        var filters = DapExceptionFilters.Select(["all"], breakOnAll: false, breakOnUncaught: false, out var warning);

        // Assert
        Assert.Empty(filters);
        Assert.Null(warning);
    }

    [Theory]
    [InlineData("""{"exceptionBreakpointFilters":[{"filter":"all"},{"label":"x"},"bad",{"filter":"unhandled"}]}""", "all,unhandled")]
    [InlineData("""{"exceptionBreakpointFilters":{}}""", "")]
    [InlineData("""null""", "")]
    public void Declared_Capabilities_AreTheFilterIdsTheyName(string json, string expected)
    {
        // Arrange
        using var capabilities = JsonDocument.Parse(json);

        // Act
        var declared = DapExceptionFilters.Declared(capabilities.RootElement);

        // Assert
        Assert.Equal(expected, string.Join(",", declared));
    }
}
