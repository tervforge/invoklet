using System.Text;
using Invoklet.Debug;
using Xunit;

namespace Invoklet.NonUI.Tests.Debug;

[Trait("Platform", "Independent")]
public sealed class DapFramingTests
{
    [Fact]
    public void Frame_NonAsciiBody_CountsItsUtf8Bytes()
    {
        // Arrange, Act
        var message = DapFraming.Frame("{\"a\":\"é\"}");

        // Assert
        Assert.Equal("Content-Length: 10\r\n\r\n{\"a\":\"é\"}", Encoding.UTF8.GetString(message));
    }

    [Fact]
    public async Task ReadBodyAsync_TwoFramedMessages_ReadsThemInTurn()
    {
        // Arrange
        using var stream = new MemoryStream([.. DapFraming.Frame("{\"seq\":1}"), .. DapFraming.Frame("{\"seq\":2}")]);

        // Act
        var first = await DapFraming.ReadBodyAsync(stream, TestContext.Current.CancellationToken);
        var second = await DapFraming.ReadBodyAsync(stream, TestContext.Current.CancellationToken);
        var end = await DapFraming.ReadBodyAsync(stream, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("{\"seq\":1}", Encoding.UTF8.GetString(first!));
        Assert.Equal("{\"seq\":2}", Encoding.UTF8.GetString(second!));
        Assert.Null(end);
    }

    [Theory]
    [InlineData("Content-Type: json\r\n\r\n{}")]
    [InlineData("Content-Length: x\r\n\r\n{}")]
    [InlineData("Content-Length: 10\r\n\r\n{}")]
    [InlineData("Content-Length: 2\r\n")]
    public async Task ReadBodyAsync_BrokenOrCutMessage_IsNull(string raw)
    {
        // Arrange
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes(raw));

        // Act
        var body = await DapFraming.ReadBodyAsync(stream, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(body);
    }

    [Fact]
    public async Task ReadBodyAsync_HeaderInOtherCaseWithMoreFields_ReadsTheBody()
    {
        // Arrange
        using var stream = new MemoryStream(Encoding.ASCII.GetBytes("X-Test: 1\r\ncontent-length: 2\r\n\r\n{}"));

        // Act
        var body = await DapFraming.ReadBodyAsync(stream, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("{}", Encoding.UTF8.GetString(body!));
    }
}
