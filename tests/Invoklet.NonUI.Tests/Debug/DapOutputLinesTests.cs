using Invoklet.Contracts.Models;
using Invoklet.Debug;
using Xunit;

namespace Invoklet.NonUI.Tests.Debug;

[Trait("Platform", "Independent")]
public sealed class DapOutputLinesTests
{
    private readonly List<(string Data, OutputKind Kind)> _emitted = [];

    private DapOutputLines CreateSut() => new((data, kind) => _emitted.Add((data, kind)));

    [Fact]
    public void Append_LineSplitAcrossEvents_PassesItOnOnceWhole()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        sut.Append("Hel", "stdout");
        sut.Append("lo\r\n\nnext", "stdout");

        // Assert
        Assert.Equal([("Hello", OutputKind.StandardOutput), ("", OutputKind.StandardOutput)], _emitted);
    }

    [Fact]
    public void Append_StderrAndStdout_AreBufferedApart()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        sut.Append("out", "stdout");
        sut.Append("err\n", "stderr");
        sut.Append("\n", "console");

        // Assert
        Assert.Equal([("err", OutputKind.StandardError), ("out", OutputKind.StandardOutput)], _emitted);
    }

    [Fact]
    public void Flush_UnfinishedLines_PassesThemOnAsPartial()
    {
        // Arrange
        var sut = CreateSut();
        sut.Append("out", "stdout");
        sut.Append("err", "stderr");

        // Act
        sut.Flush();
        sut.Flush();

        // Assert
        Assert.Equal([("out", OutputKind.StandardOutputPartial), ("err", OutputKind.StandardErrorPartial)], _emitted);
    }
}
