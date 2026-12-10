using AvaloniaEdit.CodeCompletion;
using Xunit;

namespace Invoklet.Runtime.UI.Tests.AvaloniaEdit.CodeCompletion;

// The completion list prefers, among equal matches, the name accepted more recently.
public class CompletionListRecencyTests
{
    [Fact]
    public void RecencyBonus_Should_GrowWithHowRecentlyANameWasAccepted()
    {
        CompletionList.NoteAccepted("RecencyOlderName");
        CompletionList.NoteAccepted("RecencyNewerName");

        Assert.True(CompletionList.RecencyBonus("RecencyNewerName") > CompletionList.RecencyBonus("RecencyOlderName"));
        Assert.True(CompletionList.RecencyBonus("RecencyOlderName") > 0);
        Assert.Equal(0, CompletionList.RecencyBonus("RecencyNeverAcceptedName"));
    }
}
