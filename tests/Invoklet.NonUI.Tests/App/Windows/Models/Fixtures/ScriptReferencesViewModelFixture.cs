using Invoklet.Format.MdRun;
using Invoklet.Windows.Models;

namespace Invoklet.NonUI.Tests.App.Windows.Models.Fixtures;

// ScriptReferencesViewModel has no injected dependencies; the fixture makes the script it edits and counts its edits.
internal sealed class ScriptReferencesViewModelFixture
{
    public int Edits;

    public static MdRunFrontMatter CreateFrontMatter(params string[] references) => new() { References = [.. references] };

    public ScriptReferencesViewModel CreateSut(MdRunFrontMatter? frontMatter)
    {
        var sut = new ScriptReferencesViewModel();
        sut.Load(frontMatter);
        sut.Edited += () => Edits++;
        return sut;
    }
}
