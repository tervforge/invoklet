using Avalonia.Styling;
using Invoklet.Avalonia.Themes;
using TervForge.HtmlRenderer.HtmlParser.Html.Parser;
using Xunit;

namespace Invoklet.NonUI.Tests.Avalonia.Themes;

[Trait("Platform", "Independent")]
public class HtmlThemeStylesheetTests
{
    [Fact]
    public void Wrapping_Should_BeOffByDefault_AndLeaveTheStylesheetUnchanged()
    {
        var plain = HtmlThemeStylesheet.Generate(ThemeVariant.Dark, isDark: true);

        Assert.Equal(plain, HtmlThemeStylesheet.Generate(ThemeVariant.Dark, isDark: true, wrapLongLines: false));
        Assert.DoesNotContain("pre-wrap", plain);
        Assert.DoesNotContain("break-all", plain);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Wrapping_Should_OnlyAffectPreformattedTextAndOutputLines(bool isDark)
    {
        var variant = isDark ? ThemeVariant.Dark : ThemeVariant.Light;
        var wrapped = HtmlThemeStylesheet.Generate(variant, isDark, wrapLongLines: true);
        var plain = HtmlThemeStylesheet.Generate(variant, isDark, wrapLongLines: false);
        string[] wrapping = ["pre", ".out", ".error", ".diagnostic"];
        string Rule(string css, string selector) => css.Split('\n').Single(l => l.TrimStart().StartsWith(selector + " "));

        foreach (var selector in wrapping)
        {
            Assert.Contains("white-space:pre-wrap", Rule(wrapped, selector));
            Assert.Contains("word-break:break-all", Rule(wrapped, selector));
            Assert.DoesNotContain("pre-wrap", Rule(plain, selector));
        }
        // Without wrapping, a script's output line keeps its spaces and a long token isn't broken.
        Assert.Contains("white-space:pre;", Rule(plain, ".out"));
        Assert.Contains("white-space:pre;", Rule(plain, ".error"));

        // Every other rule — Dump tables included — is the same either way.
        string Others(string css) => string.Join('\n', css.Split('\n').Where(l => !wrapping.Any(s => l.TrimStart().StartsWith(s + " "))));
        Assert.Equal(Others(plain), Others(wrapped));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheStylesheet_Should_StyleHighlightsAsAMarkerAndHeadingsAsBold_WithoutATheme(bool isDark)
    {
        var css = HtmlThemeStylesheet.Generate(isDark ? ThemeVariant.Dark : ThemeVariant.Light, isDark);

        var highlight = css.Split('\n').Single(l => l.TrimStart().StartsWith(".dp-highlight "));
        var heading = css.Split('\n').Single(l => l.TrimStart().StartsWith(".dp-heading "));
        Assert.Contains("background-color:#", highlight);
        Assert.Contains("color:#", highlight);
        Assert.Contains("font-weight:bold", heading);
    }

    [Fact]
    public void CodeBlocks_Should_PositionCopyActionInsideTheBlock()
    {
        var css = HtmlThemeStylesheet.Generate(ThemeVariant.Dark, isDark: true);

        var shell = css.Split('\n').Single(l => l.TrimStart().StartsWith(".dp-code-shell { position"));
        var copy = css.Split('\n').Single(l => l.TrimStart().StartsWith(".dp-code-copy "));

        Assert.Contains("position:relative", shell);
        Assert.Contains("position:absolute", copy);
        Assert.Contains("top:4px", copy);
        Assert.Contains("right:7px", copy);
    }

    [Fact]
    public void RowStriping_Should_ColourOnlyTheTablesOwnCells_NotTheTitleOfABoxNestedInAnEvenRow()
    {
        var css = HtmlThemeStylesheet.Generate(ThemeVariant.Dark, isDark: true);
        var rule = css.Split('\n').Single(l => l.Contains(":nth-child(even)"));
        var selector = rule[..rule.IndexOf('{')].Trim();
        var document = new HtmlParser().ParseDocument("""
            <table class="dp-table"><tbody>
            <tr><td id="odd">1</td><td><div class="dp-box"><table class="dp-table dp-boxed"><tbody><tr><td class="dp-boxstrip"><table class="dp-boxtitle"><tr><td class="dp-boxtext">A</td></tr></table></td></tr></tbody></table></div></td></tr>
            <tr><td id="even">2</td><td id="even-value"><div class="dp-box"><table class="dp-table dp-boxed"><tbody><tr><td class="dp-boxstrip"><table class="dp-boxtitle"><tr><td class="dp-boxtext">B</td></tr></table></td></tr></tbody></table></div></td></tr>
            </tbody></table>
            """);

        var striped = document.QuerySelectorAll(selector).Select(e => e.Id!).ToArray();

        Assert.Equal(["even", "even-value"], striped);
    }
}
