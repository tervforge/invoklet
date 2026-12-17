using AvaloniaEdit.Document;
using AvaloniaEdit.TextMate;
using Xunit;


namespace AvaloniaEdit.Tests.TextMate;

[Trait("Platform", "Independent")]
public class DocumentSnapshotTests
{
    #region Constructor tests

    [Fact]
    public void Constructor_Should_Throw_When_Document_Is_Null()
    {
        Assert.Throws<ArgumentNullException>(() => new DocumentSnapshot(null));
    }

    [Fact]
    public void Constructor_Should_Initialize_LineCount_From_Document()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo\ncharlie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal(3, snapshot.LineCount);
    }

    [Fact]
    public void Constructor_Should_Initialize_With_Empty_Document()
    {
        TextDocument document = new TextDocument();

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal(1, snapshot.LineCount);
        Assert.Equal("", snapshot.GetLineText(0));
    }

    [Fact]
    public void Constructor_Should_Initialize_With_Single_Line_Document()
    {
        TextDocument document = new TextDocument();
        document.Text = "hello";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal(1, snapshot.LineCount);
        Assert.Equal("hello", snapshot.GetLineText(0));
    }

    [Fact]
    public void Constructor_ShouldInitializeSnapshotFromDocument()
    {
        // Arrange
        TextDocument document = new TextDocument("alpha\r\nbeta\r\ngamma");
        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        // Act
        int lineCount = snapshot.LineCount;
        string text = snapshot.GetText();
        string firstLine = snapshot.GetLineText(0);
        string secondLine = snapshot.GetLineText(1);
        string thirdLine = snapshot.GetLineText(2);

        // Assert
        Assert.Equal(3, lineCount);
        Assert.Equal("alpha\r\nbeta\r\ngamma", text);
        Assert.Equal("alpha", firstLine);
        Assert.Equal("beta", secondLine);
        Assert.Equal("gamma", thirdLine);
    }

    #endregion Constructor tests

    #region GetLineText tests

    [Fact]
    public void DocumentSnaphot_Should_Have_CorrectLineText()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy\nbirdie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        Assert.Equal("puppy", documentSnaphot.GetLineText(0));
        Assert.Equal("pussy", documentSnaphot.GetLineText(1));
        Assert.Equal("birdie", documentSnaphot.GetLineText(2));
    }

    [Fact]
    public void GetLineText_Should_Throw_When_LineIndex_Is_Negative()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy\nbirdie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineText(-1));
    }

    [Fact]
    public void GetLineText_Should_Throw_When_LineIndex_Equals_LineCount()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy\nbirdie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineText(3));
    }

    [Fact]
    public void GetLineText_Should_Throw_When_LineIndex_Exceeds_LineCount()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy\nbirdie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineText(100));
    }

    #endregion GetLineText tests

    #region GetLineTextIncludingTerminator tests

    [Fact]
    public void DocumentSnaphot_Should_Have_CorrectLineText_Including_Terminator()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy\nbirdie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        Assert.Equal("puppy\n", documentSnaphot.GetLineTextIncludingTerminator(0));
        Assert.Equal("pussy\n", documentSnaphot.GetLineTextIncludingTerminator(1));
        Assert.Equal("birdie", documentSnaphot.GetLineTextIncludingTerminator(2));
    }

    [Fact]
    public void DocumentSnaphot_Should_Have_Correct_Line_Text_Including_Terminator_CR_LF()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        Assert.Equal("puppy\r\n", documentSnaphot.GetLineTextIncludingTerminator(0));
        Assert.Equal("pussy\r\n", documentSnaphot.GetLineTextIncludingTerminator(1));
        Assert.Equal("birdie", documentSnaphot.GetLineTextIncludingTerminator(2));
    }

    [Fact]
    public void GetLineTextIncludingTerminator_Should_Throw_When_LineIndex_Is_Negative()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineTextIncludingTerminator(-1));
    }

    [Fact]
    public void GetLineTextIncludingTerminator_Should_Throw_When_LineIndex_Equals_LineCount()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineTextIncludingTerminator(2));
    }

    #endregion GetLineTextIncludingTerminator tests

    #region GetLineTextIncludingTerminatorAsMemory tests

    [Fact]
    public void GetLineTextIncludingTerminatorAsMemory_Should_Return_Correct_Content()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy\nbirdie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal("puppy\n", snapshot.GetLineTextIncludingTerminatorAsMemory(0).ToString());
        Assert.Equal("pussy\n", snapshot.GetLineTextIncludingTerminatorAsMemory(1).ToString());
        Assert.Equal("birdie", snapshot.GetLineTextIncludingTerminatorAsMemory(2).ToString());
    }

    [Fact]
    public void GetLineTextIncludingTerminatorAsMemory_Should_Throw_When_LineIndex_Is_Negative()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineTextIncludingTerminatorAsMemory(-1));
    }

    [Fact]
    public void GetLineTextIncludingTerminatorAsMemory_Should_Throw_When_LineIndex_Equals_LineCount()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineTextIncludingTerminatorAsMemory(2));
    }

    #endregion GetLineTextIncludingTerminatorAsMemory tests

    #region GetLineTerminator tests

    [Fact]
    public void DocumentSnaphot_Should_Have_Correct_Line_Terminators()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        Assert.Equal("\r\n", documentSnaphot.GetLineTerminator(0));
        Assert.Equal("\r\n", documentSnaphot.GetLineTerminator(1));
        Assert.Equal("", documentSnaphot.GetLineTerminator(2));
    }

    [Fact]
    public void GetLineTerminator_Should_Return_LF_For_LF_Document()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy\nbirdie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal("\n", snapshot.GetLineTerminator(0));
        Assert.Equal("\n", snapshot.GetLineTerminator(1));
        Assert.Equal("", snapshot.GetLineTerminator(2));
    }

    [Fact]
    public void GetLineTerminator_Should_Throw_When_LineIndex_Is_Negative()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineTerminator(-1));
    }

    [Fact]
    public void GetLineTerminator_Should_Throw_When_LineIndex_Equals_LineCount()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineTerminator(2));
    }

    #endregion GetLineTerminator tests

    #region GetLineLength tests

    [Fact]
    public void DocumentSnaphot_Should_Have_Correct_Line_Len()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        Assert.Equal(5, documentSnaphot.GetLineLength(0));
        Assert.Equal(5, documentSnaphot.GetLineLength(1));
        Assert.Equal(6, documentSnaphot.GetLineLength(2));
    }

    [Fact]
    public void GetLineLength_Should_Throw_When_LineIndex_Is_Negative()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineLength(-1));
    }

    [Fact]
    public void GetLineLength_Should_Throw_When_LineIndex_Equals_LineCount()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineLength(2));
    }

    #endregion GetLineLength tests

    #region GetTotalLineLength tests

    [Fact]
    public void DocumentSnaphot_Should_Have_Correct_Line_Total_Len()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        Assert.Equal(7, documentSnaphot.GetTotalLineLength(0));
        Assert.Equal(7, documentSnaphot.GetTotalLineLength(1));
        Assert.Equal(6, documentSnaphot.GetTotalLineLength(2));
    }

    [Fact]
    public void GetTotalLineLength_Should_Throw_When_LineIndex_Is_Negative()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetTotalLineLength(-1));
    }

    [Fact]
    public void GetTotalLineLength_Should_Throw_When_LineIndex_Equals_LineCount()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetTotalLineLength(2));
    }

    #endregion GetTotalLineLength tests

    #region GetText tests

    [Fact]
    public void GetText_Should_Return_Full_Document_Text()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\npussy\nbirdie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal("puppy\npussy\nbirdie", snapshot.GetText());
    }

    [Fact]
    public void GetText_Should_Return_Empty_String_For_Empty_Document()
    {
        TextDocument document = new TextDocument();

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal("", snapshot.GetText());
    }

    #endregion GetText tests

    #region RemoveLines validation tests

    [Fact]
    public void RemoveLines_Should_Throw_When_StartLine_Is_Negative()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie\r\ndoggie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.RemoveLines(-1, 0));
    }

    [Fact]
    public void RemoveLines_Should_Throw_When_EndLine_Is_Less_Than_StartLine()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie\r\ndoggie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.RemoveLines(2, 1));
    }

    [Fact]
    public void RemoveLines_Should_Throw_When_EndLine_Equals_LineCount()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie\r\ndoggie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.RemoveLines(0, 4));
    }

    [Fact]
    public void RemoveLines_Should_Throw_When_EndLine_Exceeds_LineCount()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie\r\ndoggie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.RemoveLines(0, 100));
    }

    [Fact]
    public void RemoveLines_Should_Throw_When_Both_Parameters_Are_Negative()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.RemoveLines(-2, -1));
    }

    #endregion RemoveLines validation tests

    #region RemoveLines functional tests

    [Fact]
    public void DocumentSnapshot_Should_Have_Correct_Line_Count_After_Remove_All_Lines()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie\r\ndoggie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        documentSnaphot.RemoveLines(0, 3);

        Assert.Equal(0, documentSnaphot.LineCount);
    }

    [Fact]
    public void DocumentSnapshot_Should_Have_Correct_Line_Count_After_Remove_First_Line()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie\r\ndoggie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        documentSnaphot.RemoveLines(0, 0);

        Assert.Equal(3, documentSnaphot.LineCount);
    }

    [Fact]
    public void DocumentSnapshot_Should_Have_Correct_Line_Count_After_Remove_Two_First_Lines()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie\r\ndoggie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        documentSnaphot.RemoveLines(0, 1);

        Assert.Equal(2, documentSnaphot.LineCount);
    }

    [Fact]
    public void DocumentSnapshot_Should_Have_Correct_Line_Count_After_Remove_Last_Line()
    {
        TextDocument document = new TextDocument();
        document.Text = "puppy\r\npussy\r\nbirdie\r\ndoggie";

        DocumentSnapshot documentSnaphot = new DocumentSnapshot(document);

        documentSnaphot.RemoveLines(3, 3);

        Assert.Equal(3, documentSnaphot.LineCount);
    }

    [Fact]
    public void RemoveLines_Should_Remove_Middle_Lines_And_Preserve_Surrounding()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo\ncharlie\ndelta\necho";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        // Remove bravo and charlie (lines 1-2)
        snapshot.RemoveLines(1, 2);

        Assert.Equal(3, snapshot.LineCount);
    }

    [Fact]
    public void RemoveLines_Should_Remove_Single_Middle_Line()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo\ncharlie\ndelta\necho";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        // Remove charlie (line 2)
        snapshot.RemoveLines(2, 2);

        Assert.Equal(4, snapshot.LineCount);
    }

    [Fact]
    public void RemoveLines_Should_Handle_Sequential_Removals()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo\ncharlie\ndelta";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        // Remove last line first
        snapshot.RemoveLines(3, 3);
        Assert.Equal(3, snapshot.LineCount);

        // Remove first line
        snapshot.RemoveLines(0, 0);
        Assert.Equal(2, snapshot.LineCount);
    }

    [Fact]
    public void RemoveLines_Should_Throw_After_All_Lines_Removed()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        snapshot.RemoveLines(0, 1);
        Assert.Equal(0, snapshot.LineCount);

        // Any further removal should throw since there are no lines left
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.RemoveLines(0, 0));
    }

    [Fact]
    public void RemoveLines_Should_Throw_When_StartLine_Equals_LineCount_After_Prior_Removal()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo\ncharlie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        // Remove last line, leaving 2 lines (indices 0-1)
        snapshot.RemoveLines(2, 2);
        Assert.Equal(2, snapshot.LineCount);

        // startLine=2 is now out of bounds
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.RemoveLines(2, 2));
    }

    #endregion RemoveLines functional tests

    #region Accessor validation after RemoveLines tests

    [Fact]
    public void GetLineText_Should_Throw_After_All_Lines_Removed()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        snapshot.RemoveLines(0, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineText(0));
    }

    [Fact]
    public void GetLineLength_Should_Throw_After_All_Lines_Removed()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        snapshot.RemoveLines(0, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineLength(0));
    }

    [Fact]
    public void GetTotalLineLength_Should_Throw_After_All_Lines_Removed()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        snapshot.RemoveLines(0, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetTotalLineLength(0));
    }

    [Fact]
    public void GetLineTerminator_Should_Throw_After_All_Lines_Removed()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        snapshot.RemoveLines(0, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineTerminator(0));
    }

    [Fact]
    public void GetLineTextIncludingTerminator_Should_Throw_After_All_Lines_Removed()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        snapshot.RemoveLines(0, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineTextIncludingTerminator(0));
    }

    [Fact]
    public void GetLineTextIncludingTerminatorAsMemory_Should_Throw_After_All_Lines_Removed()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        snapshot.RemoveLines(0, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetLineTextIncludingTerminatorAsMemory(0));
    }

    #endregion Accessor validation after RemoveLines tests

    #region Edge case tests

    [Fact]
    public void GetLineText_Should_Return_Empty_String_For_Empty_Line()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\n\ncharlie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal("", snapshot.GetLineText(1));
    }

    [Fact]
    public void GetLineTerminator_Should_Return_Empty_For_Last_Line_Without_Terminator()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\nbravo";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal("", snapshot.GetLineTerminator(1));
    }

    [Fact]
    public void GetLineLength_Should_Return_Zero_For_Empty_Line()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\n\ncharlie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal(0, snapshot.GetLineLength(1));
    }

    [Fact]
    public void GetTotalLineLength_Should_Include_Terminator_For_Empty_Line()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\n\ncharlie";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        // Empty line still has the \n terminator, so TotalLength = 1
        Assert.Equal(1, snapshot.GetTotalLineLength(1));
    }

    [Fact]
    public void Single_Line_Document_Should_Have_Correct_Line_Properties()
    {
        TextDocument document = new TextDocument();
        document.Text = "hello";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal(1, snapshot.LineCount);
        Assert.Equal("hello", snapshot.GetLineText(0));
        Assert.Equal("hello", snapshot.GetLineTextIncludingTerminator(0));
        Assert.Equal("", snapshot.GetLineTerminator(0));
        Assert.Equal(5, snapshot.GetLineLength(0));
        Assert.Equal(5, snapshot.GetTotalLineLength(0));
    }

    [Fact]
    public void Document_With_Trailing_Newline_Should_Have_Empty_Last_Line()
    {
        TextDocument document = new TextDocument();
        document.Text = "alpha\n";

        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        Assert.Equal(2, snapshot.LineCount);
        Assert.Equal("alpha", snapshot.GetLineText(0));
        Assert.Equal("", snapshot.GetLineText(1));
    }

    #endregion Edge case tests

    [Fact]
    public void GetLineMembers_ShouldReturnExpectedValues_ForLineWithTerminator()
    {
        // Arrange
        TextDocument document = new TextDocument("alpha\r\nbeta\r\ngamma");
        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        // Act
        string lineText = snapshot.GetLineText(0);
        string lineTextIncludingTerminator = snapshot.GetLineTextIncludingTerminator(0);
        ReadOnlyMemory<char> lineMemoryIncludingTerminator = snapshot.GetLineTextIncludingTerminatorAsMemory(0);
        string terminator = snapshot.GetLineTerminator(0);
        int lineLength = snapshot.GetLineLength(0);
        int totalLineLength = snapshot.GetTotalLineLength(0);

        // Assert
        Assert.Equal("alpha", lineText);
        Assert.Equal("alpha\r\n", lineTextIncludingTerminator);
        Assert.Equal("alpha\r\n", lineMemoryIncludingTerminator.ToString());
        Assert.Equal("\r\n", terminator);
        Assert.Equal(5, lineLength);
        Assert.Equal(7, totalLineLength);
    }

    [Fact]
    public void GetLineMembers_ShouldReturnExpectedValues_ForLastLineWithoutTerminator()
    {
        // Arrange
        TextDocument document = new TextDocument("alpha\r\nbeta\r\ngamma");
        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        // Act
        string lineText = snapshot.GetLineText(2);
        string lineTextIncludingTerminator = snapshot.GetLineTextIncludingTerminator(2);
        ReadOnlyMemory<char> lineMemoryIncludingTerminator = snapshot.GetLineTextIncludingTerminatorAsMemory(2);
        string terminator = snapshot.GetLineTerminator(2);
        int lineLength = snapshot.GetLineLength(2);
        int totalLineLength = snapshot.GetTotalLineLength(2);

        // Assert
        Assert.Equal("gamma", lineText);
        Assert.Equal("gamma", lineTextIncludingTerminator);
        Assert.Equal("gamma", lineMemoryIncludingTerminator.ToString());
        Assert.Equal(string.Empty, terminator);
        Assert.Equal(5, lineLength);
        Assert.Equal(5, totalLineLength);
    }

    [Fact]
    public void RemoveLines_ShouldRemoveInclusiveRange_AndUpdateLineCount()
    {
        // Arrange
        TextDocument document = new TextDocument("line1\r\nline2\r\nline3\r\nline4");
        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        // Act
        snapshot.RemoveLines(1, 2);

        int lineCount = snapshot.LineCount;
        string firstRemainingLine = snapshot.GetLineText(0);
        string secondRemainingLine = snapshot.GetLineText(1);

        // Assert
        Assert.Equal(2, lineCount);
        Assert.Equal("line1", firstRemainingLine);
        Assert.Equal("line4", secondRemainingLine);
    }

    [Fact]
    public void Update_WithNullChangeArgs_ShouldRecomputeAllLineRanges()
    {
        // Arrange
        TextDocument document = new TextDocument("one\r\ntwo");
        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        document.Text = "first\r\nsecond\r\nthird";

        // Act
        snapshot.Update(null);

        int lineCount = snapshot.LineCount;
        string text = snapshot.GetText();
        string firstLine = snapshot.GetLineText(0);
        string secondLine = snapshot.GetLineText(1);
        string thirdLine = snapshot.GetLineText(2);

        // Assert
        Assert.Equal(3, lineCount);
        Assert.Equal("first\r\nsecond\r\nthird", text);
        Assert.Equal("first", firstLine);
        Assert.Equal("second", secondLine);
        Assert.Equal("third", thirdLine);
    }

    [Fact]
    public void Update_WithSingleLineChange_ShouldRecalculateOffsetsUsingOffsetChangeMap()
    {
        // Arrange
        TextDocument document = new TextDocument("ab\r\ncd\r\nef");
        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        DocumentChangeEventArgs change = CaptureInsertChange(document, 1, "XYZ");

        // Act
        snapshot.Update(change);

        int lineCount = snapshot.LineCount;
        string fullText = snapshot.GetText();
        string firstLine = snapshot.GetLineText(0);
        string secondLine = snapshot.GetLineText(1);
        string thirdLine = snapshot.GetLineText(2);
        string secondLineWithTerminator = snapshot.GetLineTextIncludingTerminator(1);
        int firstLineLength = snapshot.GetLineLength(0);
        int secondLineTotalLength = snapshot.GetTotalLineLength(1);

        // Assert
        Assert.Equal(3, lineCount);
        Assert.Equal("aXYZb\r\ncd\r\nef", fullText);
        Assert.Equal("aXYZb", firstLine);
        Assert.Equal("cd", secondLine);
        Assert.Equal("ef", thirdLine);
        Assert.Equal("cd\r\n", secondLineWithTerminator);
        Assert.Equal(5, firstLineLength);
        Assert.Equal(4, secondLineTotalLength);
    }

    [Fact]
    public void Update_WithLineCountChange_ShouldRecomputeAllLineRanges()
    {
        // Arrange
        TextDocument document = new TextDocument("ab\r\ncd");
        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        DocumentChangeEventArgs change = CaptureInsertChange(document, 2, "\r\nxx");

        // Act
        snapshot.Update(change);

        int lineCount = snapshot.LineCount;
        string fullText = snapshot.GetText();
        string firstLine = snapshot.GetLineText(0);
        string secondLine = snapshot.GetLineText(1);
        string thirdLine = snapshot.GetLineText(2);

        // Assert
        Assert.Equal(3, lineCount);
        Assert.Equal("ab\r\nxx\r\ncd", fullText);
        Assert.Equal("ab", firstLine);
        Assert.Equal("xx", secondLine);
        Assert.Equal("cd", thirdLine);
    }

    [Fact]
    public void Update_AfterRemovingNewline_ShouldRecomputeAllLineRanges_WhenLineCountShrinks()
    {
        // Arrange
        TextDocument document = new TextDocument("ab\r\ncd\r\nef");
        DocumentSnapshot snapshot = new DocumentSnapshot(document);

        DocumentChangeEventArgs change = CaptureRemoveChange(document, 2, 2);

        // Act
        snapshot.Update(change);

        int lineCount = snapshot.LineCount;
        string fullText = snapshot.GetText();
        string firstLine = snapshot.GetLineText(0);
        string secondLine = snapshot.GetLineText(1);

        // Assert
        Assert.Equal(2, lineCount);
        Assert.Equal("abcd\r\nef", fullText);
        Assert.Equal("abcd", firstLine);
        Assert.Equal("ef", secondLine);
    }

    private static DocumentChangeEventArgs CaptureInsertChange(TextDocument document, int offset, string text)
    {
        ChangeRecorder recorder = new ChangeRecorder();

        document.Changed += recorder.OnDocumentChanged;
        try
        {
            document.Insert(offset, text);
        }
        finally
        {
            document.Changed -= recorder.OnDocumentChanged;
        }

        Assert.NotNull(recorder.LastChange);
        return recorder.LastChange;
    }

    private static DocumentChangeEventArgs CaptureRemoveChange(TextDocument document, int offset, int length)
    {
        ChangeRecorder recorder = new ChangeRecorder();

        document.Changed += recorder.OnDocumentChanged;
        try
        {
            document.Remove(offset, length);
        }
        finally
        {
            document.Changed -= recorder.OnDocumentChanged;
        }

        Assert.NotNull(recorder.LastChange);
        return recorder.LastChange;
    }

    private sealed class ChangeRecorder
    {
        public DocumentChangeEventArgs LastChange { get; private set; }

        public void OnDocumentChanged(object sender, DocumentChangeEventArgs e)
        {
            LastChange = e;
        }
    }
}
