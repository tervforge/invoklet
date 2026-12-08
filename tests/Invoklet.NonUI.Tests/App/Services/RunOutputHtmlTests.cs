using System.Text;
using Invoklet.Contracts.Models;
using Invoklet.Services;
using Invoklet.UserControls.Models;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services;

[Trait("Platform", "Independent")]
public sealed class RunOutputHtmlTests
{
    private static string Base64(string html) => Convert.ToBase64String(Encoding.UTF8.GetBytes(html));

    [Theory]
    [InlineData(OutputKind.StandardOutput, "\n<div class=\"out\">a &lt; b</div>")]
    [InlineData(OutputKind.StandardErrorPartial, "\n<div class=\"error\">a &lt; b</div>")]
    [InlineData(OutputKind.Diagnostic, null)]
    public void Line_EachKind_IsEncodedOrLeftOut(OutputKind kind, string? expected)
    {
        // Arrange, Act
        var line = RunOutputHtml.Line("a < b", kind);

        // Assert
        Assert.Equal(expected, line);
    }

    [Fact]
    public void MultilineError_SeveralLines_KeepsThemAsBreaks()
    {
        // Arrange, Act
        var html = RunOutputHtml.MultilineError("failed\nbecause");

        // Assert
        Assert.Equal("\n<div class=\"error\">failed<br>because</div>", html);
    }

    [Fact]
    public void AppendDump_SameContainerAgain_ReplacesItsBlock()
    {
        // Arrange
        var output = new OutputHtmlViewModel();
        var blocks = new Dictionary<string, string>();
        output.Append("\n<div class=\"out\">before</div>");

        // Act
        RunOutputHtml.AppendDump(output, blocks, Base64("<span data-dp-id=\"ab12\">1</span>"));
        RunOutputHtml.AppendDump(output, blocks, Base64("<span data-dp-id=\"ab12\">2</span>"));

        // Assert
        Assert.Equal("\n<div class=\"out\">before</div>\n<div class=\"dp-dump\"><span data-dp-id=\"ab12\">2</span></div>", output.Content);
        Assert.Equal("\n<div class=\"dp-dump\"><span data-dp-id=\"ab12\">2</span></div>", blocks["ab12"]);
    }

    [Fact]
    public void AppendDump_NotBase64_ShowsItAsAnError()
    {
        // Arrange
        var output = new OutputHtmlViewModel();

        // Act
        RunOutputHtml.AppendDump(output, [], "<b>");

        // Assert
        Assert.Equal("\n<div class=\"error\">&lt;b&gt;</div>", output.Content);
    }
}
