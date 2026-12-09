using System.Text.RegularExpressions;

namespace Invoklet.Languages.CSharp.IntelliSense.Analysis;

/// <summary>A name a code action made up, for the editor to rename right away as Rider does after Extract method. The offset
/// is where the action wrote it in the analysis document, less the header: an estimate, since the edit is moved back into
/// the user's code before it reaches the editor.</summary>
internal readonly record struct RenameTarget(string Name, int Offset)
{
    // The occurrence of the name in the final code nearest the estimate; null when the code does not contain it. Roslyn picks
    // a name free in its scope, but another scope can hold the same one, hence the nearest rather than the first.
    internal int? FindIn(string code)
    {
        var offset = Offset;
        return Regex.Matches(code, $@"(?<![\w@]){Regex.Escape(Name)}(?!\w)")
            .Select(m => (int?)m.Index)
            .MinBy(index => Math.Abs(index!.Value - offset));
    }
}
