using Invoklet.Avalonia.CodeTextEditor;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Services;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class CodeFixApplicationTests
{
    private static IMaterializedFix Fix(params string[] usings) =>
        Mock.Of<IMaterializedFix>(f => f.NewCode == "Run();\n" && f.UsingsToAdd == usings);

    [Theory]
    [InlineData(CodeFixAllScope.ContainingMember, FixAllScope.ContainingMember)]
    [InlineData(CodeFixAllScope.ContainingType, FixAllScope.ContainingType)]
    [InlineData(CodeFixAllScope.Document, FixAllScope.Document)]
    public void ToContract_EachScope_IsTheSameScope(CodeFixAllScope scope, FixAllScope expected)
    {
        // Arrange, Act
        var contract = CodeFixApplication.ToContract(scope);

        // Assert
        Assert.Equal(expected, contract);
    }

    [Fact]
    public void Refusal_ScriptChanged_IsCancelled()
    {
        // Arrange, Act
        var refusal = CodeFixApplication.Refusal("Fix All", stale: true, Fix());

        // Assert
        Assert.Equal(("Fix All cancelled because the script or its context changed. Try again.", true), refusal);
    }

    [Fact]
    public void Refusal_FixNoLongerResolves_IsAnError()
    {
        // Arrange, Act
        var refusal = CodeFixApplication.Refusal("Code fix", stale: false, null);

        // Assert
        Assert.Equal(("Code fix could not be applied. Reopen the lightbulb menu to try again.", false), refusal);
    }

    [Fact]
    public void Refusal_FreshFix_IsNone()
    {
        // Arrange, Act
        var refusal = CodeFixApplication.Refusal("Code fix", stale: false, Fix());

        // Assert
        Assert.Null(refusal);
    }

    [Theory]
    [InlineData(true, "Run();\n")]
    [InlineData(false, "using System.Text;\nusing System.IO;\nRun();\n")]
    public void NewCode_UsingsToAdd_GoInTheTextOnlyWithoutAHeader(bool hasHeader, string expected)
    {
        // Arrange, Act
        var code = CodeFixApplication.NewCode(Fix("System.Text", "System.IO"), hasHeader);

        // Assert
        Assert.Equal(expected, code);
    }
}
