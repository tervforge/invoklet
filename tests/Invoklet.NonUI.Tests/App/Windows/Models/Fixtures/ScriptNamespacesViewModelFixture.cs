using Invoklet.Format.MdRun;
using Invoklet.Windows.Models;

namespace Invoklet.NonUI.Tests.App.Windows.Models.Fixtures;

// ScriptNamespacesViewModel has no injected dependencies; the fixture makes the script it edits and counts its edits.
internal sealed class ScriptNamespacesViewModelFixture
{
    public int Edits;

    public static MdRunFrontMatter CreateFrontMatter(params string[] namespaces) => new() { Namespaces = [.. namespaces] };

    public ScriptNamespacesViewModel CreateSut(MdRunFrontMatter? frontMatter)
    {
        var sut = new ScriptNamespacesViewModel();
        sut.Load(frontMatter);
        sut.Edited += () => Edits++;
        return sut;
    }
}
