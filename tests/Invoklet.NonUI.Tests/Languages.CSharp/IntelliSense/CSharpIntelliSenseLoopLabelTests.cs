using Invoklet.NonUI.Tests.Languages.CSharp.IntelliSense.Fixtures;
using Xunit;

namespace Invoklet.NonUI.Tests.Languages.CSharp.IntelliSense;

// C# 15 `break label;` / `continue label;`: after the keyword only the labels of the loops (and, for break, switches)
// around the caret are offered, innermost first.
[Trait("Platform", "Independent")]
public class CSharpIntelliSenseLoopLabelTests
{
    private const string Loops = """
        outer: for (var i = 0; i < 3; i++)
        {
            other: switch (i)
            {
                default:
                    inner: foreach (var c in "ab")
                    {
                        $
                    }
                    break;
            }
        }
        done: Console.WriteLine();
        """;

    [Theory]
    [InlineData("break |", new[] { "inner", "other", "outer" })]
    [InlineData("break o|", new[] { "inner", "other", "outer" })]
    [InlineData("continue |;", new[] { "inner", "outer" })]
    public async Task GetCompletionsAsync_Should_OfferOnlyTheEnclosingLabels(string statement, string[] expected)
    {
        using var service = new CSharpIntelliSenseFixture().CreateSut();
        var marked = Loops.Replace("$", statement);
        var position = marked.IndexOf('|');
        var code = marked.Remove(position, 1);

        var result = await service.GetCompletionsAsync(code, position, ct: TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(expected, result!.Items.Select(i => i.DisplayText));
    }

    [Fact]
    public async Task GetCompletionsAsync_Should_OfferNoLabelOfALoopOutsideALambda()
    {
        using var service = new CSharpIntelliSenseFixture().CreateSut();
        const string marked = """
            outer: for (;;)
            {
                Action a = () => { while (true) { break | } };
            }
            """;
        var position = marked.IndexOf('|');
        var code = marked.Remove(position, 1);

        var result = await service.GetCompletionsAsync(code, position, ct: TestContext.Current.CancellationToken);

        Assert.True(result is null || result.Items.Count == 0);
    }
}
