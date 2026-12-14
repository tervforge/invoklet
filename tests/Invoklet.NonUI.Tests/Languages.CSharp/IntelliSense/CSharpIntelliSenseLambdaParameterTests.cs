using Invoklet.NonUI.Tests.Languages.CSharp.IntelliSense.Fixtures;
using Xunit;

namespace Invoklet.NonUI.Tests.Languages.CSharp.IntelliSense;

// A lambda's parameter typed as its whole body ("ToDictionary(x => x)") must be offered even when the
// lambda ends at the caret: right after "x" is already outside the lambda's scope.
[Trait("Platform", "Independent")]
public class CSharpIntelliSenseLambdaParameterTests
{
    [Theory]
    [InlineData("var d = new[] { \"a\" }.ToDictionary(x => x|)")]
    [InlineData("var d = new[] { \"a\" }.ToDictionary(x=> x|);")]
    [InlineData("var d = new[] { \"a\" }.ToDictionary(x=> x|;")]
    [InlineData("var d = new[] { \"a\" }.ToDictionary(x => x|, x => 1);")]
    [InlineData("var d = new[] { \"a\" }.ToDictionary(x => x|")]
    public async Task GetCompletionsAsync_Should_Offer_TheLambdaParameter_WhenTheLambdaEndsAtTheCaret(string marked)
    {
        using var service = new CSharpIntelliSenseFixture().CreateSut();
        var position = marked.IndexOf('|');
        var code = marked.Remove(position, 1);

        var result = await service.GetCompletionsAsync(code, position, ct: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Contains(result!.Items, i => i.DisplayText == "x");
    }
}
