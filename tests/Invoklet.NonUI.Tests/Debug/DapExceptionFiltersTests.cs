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
        var filters = DapExceptionFilters.Select(["unhandled"], breakOnAll: true, breakOnUncaught: false, out var warning);

        // Assert
        Assert.Equal(["unhandled"], filters);
        Assert.Equal("The debugger doesn't support breaking on all exceptions; breaking on unhandled exceptions only.", warning);
    }

    [Theory]
    [InlineData("user-unhandled,all")]
    [InlineData("")]
    public void Select_UncaughtNotDeclared_AsksForNoFilter(string declared)
    {
        // netcoredbg stops on exceptions that end the process without a filter; its "user-unhandled"
        // would also stop on exceptions an async method hands to its task and the script then catches.

        // Arrange, Act
        var filters = DapExceptionFilters.Select(declared.Split(',', StringSplitOptions.RemoveEmptyEntries),
            breakOnAll: false, breakOnUncaught: true, out var warning);

        // Assert
        Assert.Empty(filters);
        Assert.Null(warning);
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
