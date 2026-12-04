using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Invoklet.UserControls;
using Invoklet.UserControls.Models;
using TervForge.HtmlRenderer;
using TervForge.HtmlRenderer.Avalonia;
using Xunit;

namespace Invoklet.Runtime.UI.Tests.App.UserControls;

// Selecting text in the results with the mouse: from where the button went down, whatever the mouse does next, and from anywhere in the panel.
public sealed class ResultsSelectionTests
{
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyz";

    private static async Task<(Window Window, OutputHtmlView View, HtmlLabel Panel)> ShowAsync(string body, double width = 800)
    {
        var model = new OutputHtmlViewModel { Css = "body { margin:0; font:20px monospace; }" };
        model.Append(body);
        var view = new OutputHtmlView { DataContext = model };
        var window = new Window { Width = width, Height = 400, Content = view };
        window.Show();
        await OutputHtmlViewTests.FlushPendingApply(view);
        window.UpdateLayout();
        return (window, view, view.FindControl<HtmlLabel>("OutputHtml")!);
    }

    private static void Drag(Window window, Point from, params Point[] moves)
    {
        window.MouseDown(from, MouseButton.Left);
        foreach (var move in moves) window.MouseMove(move, RawInputModifiers.LeftMouseButton);
        window.MouseUp(moves[^1], MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static string Characters(string text) => $"<div style=\"word-break:break-all\">{text}</div>";

    private static double CharacterStep(OutputHtmlView view)
    {
        var range = view.RenderedDocument!.CreateRange();
        var letters = view.RenderedDocument.QuerySelector("div")!.FirstChild!;
        range.StartWith(letters, 0);
        range.EndWith(letters, Alphabet.Length);
        return range.GetBoundingClientRect().Width / Alphabet.Length;
    }

    [AvaloniaFact]
    public async Task Drag_TheFirstMoveFarFromThePress_StartsWhereTheButtonWentDown()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync(Characters(Alphabet));
        var step = CharacterStep(view);

        // Act
        Drag(window, new Point(step * 2 + step / 4, 10), new Point(step * 6 + step / 4, 10));

        // Assert
        Assert.Equal("cdef", panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Drag_FromTheLeftOfALetter_TakesThatLetter()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync(Characters(Alphabet));
        var step = CharacterStep(view);

        // Act
        Drag(window, new Point(step / 4, 10), new Point(step / 2, 10), new Point(step * 3 + step / 4, 10));

        // Assert
        Assert.Equal("abc", panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Drag_FromTheEmptySpaceBelow_SelectsUpToThePoint()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync(Characters(Alphabet));
        var step = CharacterStep(view);

        // Act
        Drag(window, new Point(step * 30, 300), new Point(step * 28, 200), new Point(step * 23 + step / 4, 10));

        // Assert
        Assert.Equal("xyz", panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Drag_IntoTheEmptySpaceBelow_SelectsToTheEndOfTheText()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync(Characters(Alphabet));
        var step = CharacterStep(view);

        // Act
        Drag(window, new Point(step * 23 + step / 4, 10), new Point(step * 24, 200), new Point(step * 24, 300));

        // Assert
        Assert.Equal("xyz", panel.SelectedText);
        window.Close();
    }

    // Selecting past the end of a long output repaints the selection only: the page shown keeps its layout, and output
    // appended next is laid out on its own instead of with the whole page.
    [AvaloniaFact]
    public async Task Drag_FromTheEmptySpaceBelow_KeepsTheLayoutForAppendedOutput()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync(Characters(Alphabet));
        var step = CharacterStep(view);
        var document = view.RenderedDocument;

        // Act
        Drag(window, new Point(step * 30, 300), new Point(step * 28, 200), new Point(step * 23 + step / 4, 10));
        ((OutputHtmlViewModel)view.DataContext!).Append(Characters("next"));
        await OutputHtmlViewTests.FlushPendingApply(view);

        // Assert
        Assert.Same(document, view.RenderedDocument);
        Assert.Contains("next", view.RenderedHtml);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Drag_FromAboveTheFirstLine_StartsAtItsBeginning()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync($"<div style=\"margin-top:60px;word-break:break-all\">{Alphabet}</div>");
        var step = CharacterStep(view);

        // Act
        Drag(window, new Point(step * 2 + step / 4, 10), new Point(step * 4, 30), new Point(step * 6 + step / 4, 70));

        // Assert
        Assert.Equal("abcdef", panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Press_OnSelectedText_StartsANewSelection()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync(Characters(Alphabet));
        var step = CharacterStep(view);
        Drag(window, new Point(step / 4, 10), new Point(step * 10 + step / 4, 10));

        // Act
        Drag(window, new Point(step * 2 + step / 4, 10), new Point(step * 5 + step / 4, 10));

        // Assert
        Assert.Equal("cde", panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Click_OnSelectedText_TakesTheSelectionAway()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync(Characters(Alphabet));
        var step = CharacterStep(view);
        Drag(window, new Point(step / 4, 10), new Point(step * 10 + step / 4, 10));
        var inside = new Point(step * 5, 10);

        // Act
        window.MouseDown(inside, MouseButton.Left);
        window.MouseUp(inside, MouseButton.Left);

        // Assert
        Assert.True(string.IsNullOrEmpty(panel.SelectedText));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("&quot;Ann Lee&quot;", "Ann Lee")]
    [InlineData("&apos;x&apos;", "x")]
    [InlineData("&quot;say &quot;hi&quot; now&quot;", "say \"hi\" now")]
    public async Task SelectAll_AStringValue_CopiesItWithoutItsOuterQuotes(string shown, string expected)
    {
        // Arrange
        var (window, _, panel) = await ShowAsync($"<div><span class=\"dp-string\">{shown}</span></div>");

        // Act
        panel.SelectAll();

        // Assert
        Assert.Equal(expected, panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task SelectAll_TextThatIsNoStringValue_KeepsItsQuotes()
    {
        // Arrange
        var (window, _, panel) = await ShowAsync("<div>&quot;plain&quot;</div>");

        // Act
        panel.SelectAll();

        // Assert
        Assert.Equal("\"plain\"", panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task SelectAll_RowsOfATable_HaveTabsBetweenCellsAndNoneAtTheEnd()
    {
        // Arrange
        var (window, _, panel) = await ShowAsync("<table><tr><td>a</td><td>b</td></tr><tr><td>c</td><td>d</td></tr></table>");

        // Act
        panel.SelectAll();

        // Assert
        Assert.Equal("a\tb\nc\td", panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task NewOutput_AtTheEnd_KeepsTheSelection()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync(Characters(Alphabet));
        var step = CharacterStep(view);
        Drag(window, new Point(step * 2 + step / 4, 10), new Point(step * 5 + step / 4, 10));

        // Act
        ((OutputHtmlViewModel)view.DataContext!).Append("<div>more</div>");
        await OutputHtmlViewTests.FlushPendingApply(view);
        window.UpdateLayout();

        // Assert
        Assert.Equal("cde", panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task NewOutput_AfterSelectAll_SelectsItToo()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync("<div>one</div>");
        panel.SelectAll();

        // Act
        ((OutputHtmlViewModel)view.DataContext!).Append("<div>two</div>");
        await OutputHtmlViewTests.FlushPendingApply(view);
        window.UpdateLayout();

        // Assert
        Assert.Contains("two", panel.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task OtherOutput_ThanTheSelectedOne_TakesTheSelectionAway()
    {
        // Arrange
        var (window, view, panel) = await ShowAsync(Characters(Alphabet));
        var step = CharacterStep(view);
        Drag(window, new Point(step * 2 + step / 4, 10), new Point(step * 5 + step / 4, 10));

        // Act
        ((OutputHtmlViewModel)view.DataContext!).Replace(Characters(Alphabet), "<div>something else</div>");
        await OutputHtmlViewTests.FlushPendingApply(view);
        window.UpdateLayout();

        // Assert
        Assert.True(string.IsNullOrEmpty(panel.SelectedText));
        window.Close();
    }

    [AvaloniaFact]
    public async Task SelectAll_ATokenBrokenAcrossLines_IsOneTokenWhenCopied()
    {
        // Arrange
        var token = string.Concat(Enumerable.Repeat(Alphabet, 12));
        var (window, view, panel) = await ShowAsync(Characters(token), width: 300);

        // Act
        panel.SelectAll();

        // Assert
        await view.CopyResultsAsync();
        Assert.Equal(token, await window.Clipboard!.TryGetTextAsync());
        window.Close();
    }

    [AvaloniaFact]
    public async Task SelectAll_TwoCellsOfStrings_TakesTheQuotesOffEach()
    {
        // Arrange
        var (window, _, panel) = await ShowAsync("<table><tr><td><span class=\"dp-string\">&quot;Ann&quot;</span></td><td><span class=\"dp-string\">&quot;Bob&quot;</span></td></tr></table>");

        // Act
        panel.SelectAll();

        // Assert
        Assert.Equal("Ann\tBob", panel.SelectedText);
        window.Close();
    }
}
