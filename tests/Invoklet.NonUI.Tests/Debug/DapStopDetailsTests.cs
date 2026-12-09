using Invoklet.Contracts.Models;
using Invoklet.Debug;
using Invoklet.Debug.Protocol;
using Xunit;

namespace Invoklet.NonUI.Tests.Debug;

[Trait("Platform", "Independent")]
public sealed class DapStopDetailsTests
{
    [Theory]
    [InlineData("breakpoint", DebugStopReason.Breakpoint)]
    [InlineData("exception", DebugStopReason.Exception)]
    [InlineData("goto", null)]
    [InlineData(null, null)]
    public void ToStopReason_EventReason_IsTheRunsReason(string? reason, DebugStopReason? expected)
    {
        // Arrange, Act
        var stop = DapStopDetails.ToStopReason(reason);

        // Assert
        Assert.Equal(expected, stop);
    }

    [Fact]
    public void ToExceptionInfo_FullDetails_PrefersTheFullTypeNameAndKeepsTheInnerOne()
    {
        // Arrange
        var info = new ExceptionInfoResponseBody
        {
            breakMode = "userUnhandled",
            description = "described",
            details = new ExceptionDetails
            {
                typeName = "InvalidOperationException",
                fullTypeName = "System.InvalidOperationException",
                message = "outer",
                stackTrace = "  at Main()",
                innerException = [new ExceptionDetails { typeName = "IOException", message = "inner" }],
            },
        };

        // Act
        var exception = DapStopDetails.ToExceptionInfo(info, "stopped", "$exception type");

        // Assert
        Assert.Equal(new DebugExceptionInfo("System.InvalidOperationException", "outer", "stopped", "  at Main()", IsUnhandled: true,
            new DebugExceptionInfo("IOException", "inner", null, null, IsUnhandled: false, null)), exception);
    }

    [Fact]
    public void ToExceptionInfo_BlankDetails_FallsBackToTheIdTheDescriptionAndNotUnhandled()
    {
        // Arrange
        var info = new ExceptionInfoResponseBody
        {
            exceptionId = "System.Exception",
            description = "described",
            breakMode = "always",
            details = new ExceptionDetails { typeName = " ", message = "" }
        };

        // Act
        var exception = DapStopDetails.ToExceptionInfo(info, null, "fallback");

        // Assert
        Assert.Equal(new DebugExceptionInfo("System.Exception", "described", null, null, IsUnhandled: false, null), exception);
    }

    [Fact]
    public void ToExceptionInfo_DeepInnerChain_StopsAfterEightLevels()
    {
        // Arrange
        var details = new ExceptionDetails { typeName = "Leaf" };
        for (var i = 0; i < 20; i++) details = new ExceptionDetails { typeName = $"Level{i}", innerException = [details] };
        var info = new ExceptionInfoResponseBody { details = details };

        // Act
        var exception = DapStopDetails.ToExceptionInfo(info, null, null);

        // Assert
        var depth = 0;
        for (var inner = exception.InnerException; inner is not null; inner = inner.InnerException) depth++;
        Assert.Equal(8, depth);
    }
}
