using System.Text;
using Invoklet.Languages.DotnetCommon;
using Xunit;

namespace Invoklet.NonUI.Tests.Languages.DotnetCommon;

[Trait("Platform", "Independent")]
public sealed class ScriptOutputProtocolTests
{
    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void TryFindRecord_ADumpAfterPartialText_FindsItWhereItStarts()
    {
        // Arrange
        var line = "progress: " + ScriptOutputProtocol.DumpPrefix + Base64("<b>x</b>");

        // Act
        var found = ScriptOutputProtocol.TryFindRecord(line, acceptsInput: false, out var index);

        // Assert
        Assert.True(found);
        Assert.Equal(10, index);
    }

    [Theory]
    [InlineData("plain text")]
    [InlineData("\x1enot base64!")]
    [InlineData("\x1d trailing")]
    public void TryFindRecord_NoValidRecord_FindsNothing(string line)
    {
        // Act
        var found = ScriptOutputProtocol.TryFindRecord(line, acceptsInput: true, out var index);

        // Assert
        Assert.False(found);
        Assert.Equal(-1, index);
    }

    [Fact]
    public void TryFindRecord_TheStopMarker_FindsIt()
    {
        // Act
        var found = ScriptOutputProtocol.TryFindRecord("\x1d", acceptsInput: false, out var index);

        // Assert
        Assert.True(found);
        Assert.Equal(0, index);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void TryFindRecord_AnInputRequest_CountsOnlyWhileInputIsAccepted(bool acceptsInput, bool expected)
    {
        // Arrange
        var line = ScriptOutputProtocol.InputRequestPrefix + Base64("{}") + "\r";

        // Act
        var found = ScriptOutputProtocol.TryFindRecord(line, acceptsInput, out _);

        // Assert
        Assert.Equal(expected, found);
    }

    [Fact]
    public void ParseInputRequest_EveryField_ReadsThem()
    {
        // Arrange
        var payload = Base64("""{"Prompt":"Key?","IsPassword":true,"Secret":"api","Value":"v","Remove":true,"Read":true,"Path":"data"}""");

        // Act
        var request = ScriptOutputProtocol.ParseInputRequest(payload);

        // Assert
        Assert.Equal(new ScriptInputRequest("Key?", true, "api", "v", true, true, "data"), request);
    }

    [Theory]
    [InlineData("not base64")]
    [InlineData("bm90IGpzb24=")]
    public void ParseInputRequest_NotARequest_IsEmpty(string payload)
    {
        // Act
        var request = ScriptOutputProtocol.ParseInputRequest(payload);

        // Assert
        Assert.Equal(default, request);
    }

    [Fact]
    public void ParseInputRequest_FieldsOfTheWrongKind_AreIgnored()
    {
        // Arrange
        var payload = Base64("""{"Prompt":1,"IsPassword":"yes","Secret":null}""");

        // Act
        var request = ScriptOutputProtocol.ParseInputRequest(payload);

        // Assert
        Assert.Equal(default, request);
    }
}
