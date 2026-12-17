// Copyright (c) 2014 AlphaSierraPapa for the SharpDevelop Team
// 
// Permission is hereby granted, free of charge, to any person obtaining a copy of this
// software and associated documentation files (the "Software"), to deal in the Software
// without restriction, including without limitation the rights to use, copy, modify, merge,
// publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons
// to whom the Software is furnished to do so, subject to the following conditions:
// 
// The above copyright notice and this permission notice shall be included in all copies or
// substantial portions of the Software.
// 
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED,
// INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR
// PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE
// FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
// OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
// DEALINGS IN THE SOFTWARE.

using AvaloniaEdit.Document;
using Xunit;

namespace AvaloniaEdit.Tests.Utils;

[Trait("Platform", "Independent")]
public class CaretNavigationTests
{
    int GetNextCaretStop(string text, int offset, CaretPositioningMode mode)
    {
        return TextUtilities.GetNextCaretPosition(new StringTextSource(text), offset, LogicalDirection.Forward, mode);
    }

    int GetPrevCaretStop(string text, int offset, CaretPositioningMode mode)
    {
        return TextUtilities.GetNextCaretPosition(new StringTextSource(text), offset, LogicalDirection.Backward, mode);
    }

    [Fact]
    public void CaretStopInEmptyString()
    {
        Assert.Equal(0, GetNextCaretStop("", -1, CaretPositioningMode.Normal));
        Assert.Equal(-1, GetNextCaretStop("", 0, CaretPositioningMode.Normal));
        Assert.Equal(-1, GetPrevCaretStop("", 0, CaretPositioningMode.Normal));
        Assert.Equal(0, GetPrevCaretStop("", 1, CaretPositioningMode.Normal));

        Assert.Equal(-1, GetNextCaretStop("", -1, CaretPositioningMode.WordStart));
        Assert.Equal(-1, GetNextCaretStop("", -1, CaretPositioningMode.WordBorder));
        Assert.Equal(-1, GetPrevCaretStop("", 1, CaretPositioningMode.WordStart));
        Assert.Equal(-1, GetPrevCaretStop("", 1, CaretPositioningMode.WordBorder));
    }

    [Fact]
    public void StartOfDocumentWithWordStart()
    {
        Assert.Equal(0, GetNextCaretStop("word", -1, CaretPositioningMode.Normal));
        Assert.Equal(0, GetNextCaretStop("word", -1, CaretPositioningMode.WordStart));
        Assert.Equal(0, GetNextCaretStop("word", -1, CaretPositioningMode.WordBorder));

        Assert.Equal(0, GetPrevCaretStop("word", 1, CaretPositioningMode.Normal));
        Assert.Equal(0, GetPrevCaretStop("word", 1, CaretPositioningMode.WordStart));
        Assert.Equal(0, GetPrevCaretStop("word", 1, CaretPositioningMode.WordBorder));
    }

    [Fact]
    public void StartOfDocumentNoWordStart()
    {
        Assert.Equal(0, GetNextCaretStop(" word", -1, CaretPositioningMode.Normal));
        Assert.Equal(1, GetNextCaretStop(" word", -1, CaretPositioningMode.WordStart));
        Assert.Equal(1, GetNextCaretStop(" word", -1, CaretPositioningMode.WordBorder));

        Assert.Equal(0, GetPrevCaretStop(" word", 1, CaretPositioningMode.Normal));
        Assert.Equal(-1, GetPrevCaretStop(" word", 1, CaretPositioningMode.WordStart));
        Assert.Equal(-1, GetPrevCaretStop(" word", 1, CaretPositioningMode.WordBorder));
    }

    [Fact]
    public void EndOfDocumentWordBorder()
    {
        Assert.Equal(4, GetNextCaretStop("word", 3, CaretPositioningMode.Normal));
        Assert.Equal(-1, GetNextCaretStop("word", 3, CaretPositioningMode.WordStart));
        Assert.Equal(4, GetNextCaretStop("word", 3, CaretPositioningMode.WordBorder));

        Assert.Equal(4, GetPrevCaretStop("word", 5, CaretPositioningMode.Normal));
        Assert.Equal(0, GetPrevCaretStop("word", 5, CaretPositioningMode.WordStart));
        Assert.Equal(4, GetPrevCaretStop("word", 5, CaretPositioningMode.WordBorder));
    }

    [Fact]
    public void EndOfDocumentNoWordBorder()
    {
        Assert.Equal(4, GetNextCaretStop("txt ", 3, CaretPositioningMode.Normal));
        Assert.Equal(-1, GetNextCaretStop("txt ", 3, CaretPositioningMode.WordStart));
        Assert.Equal(-1, GetNextCaretStop("txt ", 3, CaretPositioningMode.WordBorder));

        Assert.Equal(4, GetPrevCaretStop("txt ", 5, CaretPositioningMode.Normal));
        Assert.Equal(0, GetPrevCaretStop("txt ", 5, CaretPositioningMode.WordStart));
        Assert.Equal(3, GetPrevCaretStop("txt ", 5, CaretPositioningMode.WordBorder));
    }

    [Fact]
    public void SingleCharacterOutsideBMP()
    {
        string c = "\U0001D49E";
        Assert.Equal(2, GetNextCaretStop(c, 0, CaretPositioningMode.Normal));
        Assert.Equal(0, GetPrevCaretStop(c, 2, CaretPositioningMode.Normal));
    }

    [Fact]
    public void DetectWordBordersOutsideBMP()
    {
        string c = " a\U0001D49Eb ";
        Assert.Equal(1, GetNextCaretStop(c, 0, CaretPositioningMode.WordBorder));
        Assert.Equal(5, GetNextCaretStop(c, 1, CaretPositioningMode.WordBorder));

        Assert.Equal(5, GetPrevCaretStop(c, 6, CaretPositioningMode.WordBorder));
        Assert.Equal(1, GetPrevCaretStop(c, 5, CaretPositioningMode.WordBorder));
    }

    [Fact]
    public void DetectWordBordersOutsideBMP2()
    {
        string c = " \U0001D49E\U0001D4AA ";
        Assert.Equal(1, GetNextCaretStop(c, 0, CaretPositioningMode.WordBorder));
        Assert.Equal(5, GetNextCaretStop(c, 1, CaretPositioningMode.WordBorder));

        Assert.Equal(5, GetPrevCaretStop(c, 6, CaretPositioningMode.WordBorder));
        Assert.Equal(1, GetPrevCaretStop(c, 5, CaretPositioningMode.WordBorder));
    }

    [Fact]
    public void CombiningMark()
    {
        string str = " x͆ ";
        Assert.Equal(3, GetNextCaretStop(str, 1, CaretPositioningMode.Normal));
        Assert.Equal(1, GetPrevCaretStop(str, 3, CaretPositioningMode.Normal));
    }

    [Fact]
    public void StackedCombiningMark()
    {
        string str = " x͆͆͆͆ ";
        Assert.Equal(6, GetNextCaretStop(str, 1, CaretPositioningMode.Normal));
        Assert.Equal(1, GetPrevCaretStop(str, 6, CaretPositioningMode.Normal));
    }

    [Fact]
    public void SingleClosingBraceAtLineEnd()
    {
        string str = "\t\t}";
        Assert.Equal(2, GetNextCaretStop(str, 1, CaretPositioningMode.WordStart));
        Assert.Equal(-1, GetPrevCaretStop(str, 1, CaretPositioningMode.WordStart));
    }
}
