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
using AvaloniaEdit.Editing;
using Xunit;

namespace AvaloniaEdit.Tests.Editing;

[Trait("Platform", "Independent")]
public class TextSegmentReadOnlySectionTests
{
    TextSegmentCollection<TextSegment> segments;
    TextSegmentReadOnlySectionProvider<TextSegment> provider;

    public TextSegmentReadOnlySectionTests()
    {
        segments = new TextSegmentCollection<TextSegment>();
        provider = new TextSegmentReadOnlySectionProvider<TextSegment>(segments);
    }

    [Fact]
    public void InsertionPossibleWhenNothingIsReadOnly()
    {
        Assert.True(provider.CanInsert(0));
        Assert.True(provider.CanInsert(100));
    }

    [Fact]
    public void DeletionPossibleWhenNothingIsReadOnly()
    {
        var result = provider.GetDeletableSegments(new SimpleSegment(10, 20)).ToList();
        Assert.Single(result);
        Assert.Equal(10, result[0].Offset);
        Assert.Equal(20, result[0].Length);
    }

    [Fact]
    public void EmptyDeletionPossibleWhenNothingIsReadOnly()
    {
        var result = provider.GetDeletableSegments(new SimpleSegment(10, 0)).ToList();
        Assert.Single(result);
        Assert.Equal(10, result[0].Offset);
        Assert.Equal(0, result[0].Length);
    }

    [Fact]
    public void InsertionPossibleBeforeReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 10, EndOffset = 15 });
        Assert.True(provider.CanInsert(5));
    }

    [Fact]
    public void InsertionPossibleAtStartOfReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 10, EndOffset = 15 });
        Assert.True(provider.CanInsert(10));
    }

    [Fact]
    public void InsertionImpossibleInsideReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 10, EndOffset = 15 });
        Assert.False(provider.CanInsert(11));
        Assert.False(provider.CanInsert(12));
        Assert.False(provider.CanInsert(13));
        Assert.False(provider.CanInsert(14));
    }

    [Fact]
    public void InsertionPossibleAtEndOfReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 10, EndOffset = 15 });
        Assert.True(provider.CanInsert(15));
    }

    [Fact]
    public void InsertionPossibleBetweenReadOnlySegments()
    {
        segments.Add(new TextSegment { StartOffset = 10, EndOffset = 15 });
        segments.Add(new TextSegment { StartOffset = 15, EndOffset = 20 });
        Assert.True(provider.CanInsert(15));
    }

    [Fact]
    public void DeletionImpossibleInReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 10, Length = 5 });
        var result = provider.GetDeletableSegments(new SimpleSegment(11, 2)).ToList();
        Assert.Empty(result);
    }

    [Fact]
    public void EmptyDeletionImpossibleInReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 10, Length = 5 });
        var result = provider.GetDeletableSegments(new SimpleSegment(11, 0)).ToList();
        Assert.Empty(result);
    }

    [Fact]
    public void EmptyDeletionPossibleAtStartOfReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 10, Length = 5 });
        var result = provider.GetDeletableSegments(new SimpleSegment(10, 0)).ToList();
        Assert.Single(result);
        Assert.Equal(10, result[0].Offset);
        Assert.Equal(0, result[0].Length);
    }

    [Fact]
    public void EmptyDeletionPossibleAtEndOfReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 10, Length = 5 });
        var result = provider.GetDeletableSegments(new SimpleSegment(15, 0)).ToList();
        Assert.Single(result);
        Assert.Equal(15, result[0].Offset);
        Assert.Equal(0, result[0].Length);
    }

    [Fact]
    public void DeletionAroundReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 20, Length = 5 });
        var result = provider.GetDeletableSegments(new SimpleSegment(15, 16)).ToList();
        Assert.Equal(2, result.Count);
        Assert.Equal(15, result[0].Offset);
        Assert.Equal(5, result[0].Length);
        Assert.Equal(25, result[1].Offset);
        Assert.Equal(6, result[1].Length);
    }

    [Fact]
    public void DeleteLastCharacterInReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 20, Length = 5 });
        var result = provider.GetDeletableSegments(new SimpleSegment(24, 1)).ToList();
        Assert.Empty(result);
        /* // we would need this result for the old Backspace code so that the last character doesn't get selected:
			Assert.Equal(1, result.Count);
			Assert.Equal(25, result[0].Offset);
			Assert.Equal(0, result[0].Length);*/
    }

    [Fact]
    public void DeleteFirstCharacterInReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 20, Length = 5 });
        var result = provider.GetDeletableSegments(new SimpleSegment(20, 1)).ToList();
        Assert.Empty(result);
        /* // we would need this result for the old Delete code so that the first character doesn't get selected:
			Assert.Equal(1, result.Count);
			Assert.Equal(2, result[0].Offset);
			Assert.Equal(0, result[0].Length);*/
    }

    [Fact]
    public void DeleteWholeReadOnlySegment()
    {
        segments.Add(new TextSegment { StartOffset = 20, Length = 5 });
        var result = provider.GetDeletableSegments(new SimpleSegment(20, 5)).ToList();
        Assert.Empty(result);
    }
}
