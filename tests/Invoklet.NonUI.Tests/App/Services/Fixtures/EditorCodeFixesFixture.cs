using AvaloniaEdit.Document;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Format.MdRun;
using Invoklet.Services;
using Moq;

namespace Invoklet.NonUI.Tests.App.Services.Fixtures;

internal sealed class EditorCodeFixesFixture
{
    public const string Code = "var x = 1;";

    public Mock<IEditorCodeFixView> View { get; } = new();
    public Mock<IIntelliSenseService> IntelliSense { get; } = new();
    public TextDocument Document { get; } = new(Code);

    public EditorCodeFixesFixture()
    {
        View.SetupGet(view => view.Document).Returns(() => Document);
        View.Setup(view => view.OnUiThreadAsync(It.IsAny<Action>())).Callback<Action>(action => action()).Returns(Task.CompletedTask);
    }

    public EditorCodeFixes CreateSut() => new(View.Object, IntelliSense.Object);

    /// <summary>The script is a .inv document, with front matter for its namespaces.</summary>
    public void HasFrontMatter() => View.SetupGet(view => view.Script).Returns(new MdRunDocument { FrontMatter = new MdRunFrontMatter() });

    public static IMaterializedFix Fix(string newCode, params string[] usings)
    {
        var fix = new Mock<IMaterializedFix>();
        fix.SetupGet(item => item.NewCode).Returns(newCode);
        fix.SetupGet(item => item.UsingsToAdd).Returns(usings);
        return fix.Object;
    }

    public static IMaterializedFix FixNaming(string newCode, int renameOffset, params string[] usings)
    {
        var fix = Mock.Get(Fix(newCode, usings));
        fix.SetupGet(item => item.RenameOffset).Returns(renameOffset);
        return fix.Object;
    }
}
