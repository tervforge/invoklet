using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Xunit;

namespace AvaloniaEdit.Tests.Rendering;

public class TextViewTests
{
    // https://github.com/AvaloniaUI/Avalonia/blob/master/src/Headless/Avalonia.Headless/HeadlessPlatformStubs.cs#L126
    private const int HeadlessGlyphAdvance = 8;

    [AvaloniaFact]
    public void Visual_Line_Should_Create_Two_Text_Lines_When_Wrapping()
    {
        TextView textView = new TextView();

        TextDocument document = new TextDocument("hello world".ToCharArray());

        textView.Document = document;

        ((ILogicalScrollable)textView).CanHorizontallyScroll = false;
        textView.Width = HeadlessGlyphAdvance * 8;

        textView.Measure(Size.Infinity);

        VisualLine visualLine = textView.GetOrConstructVisualLine(document.Lines[0]);

        Assert.Equal(2, visualLine.TextLines.Count);
        Assert.Equal("hello ", new string(visualLine.TextLines[0].TextRuns[0].Text.Span));
        Assert.Equal("world", new string(visualLine.TextLines[1].TextRuns[0].Text.Span));
    }

    [AvaloniaFact]
    public void Visual_Line_Should_Create_One_Text_Lines_When_Not_Wrapping()
    {
        TextView textView = new TextView();

        TextDocument document = new TextDocument("hello world".ToCharArray());

        textView.Document = document;
        textView.EnsureVisualLines();
        ((ILogicalScrollable)textView).CanHorizontallyScroll = false;
        textView.Width = HeadlessGlyphAdvance * 500;

        textView.Measure(Size.Infinity);

        VisualLine visualLine = textView.GetOrConstructVisualLine(document.Lines[0]);

        Assert.Single(visualLine.TextLines);
        Assert.Equal("hello world", new string(visualLine.TextLines[0].TextRuns[0].Text.Span));
    }
}
