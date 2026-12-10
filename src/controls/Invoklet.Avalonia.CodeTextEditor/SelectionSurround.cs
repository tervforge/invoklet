namespace Invoklet.Avalonia.CodeTextEditor;

/// <summary>
/// Puts the lines a selection touches inside a surround template, such as an <c>if</c> block. Pure
/// text arithmetic like <see cref="LineCommentToggle"/>: <see cref="Compute"/> says which text to
/// replace and the snippet template to expand there; <see cref="CodeTextEditor.ExpandSnippet"/>
/// indents it to the first touched line.
/// </summary>
/// <remarks>
/// Lines are touched as for <see cref="LineCommentToggle"/>. The template's
/// <see cref="SelectionMarker"/> takes them, each one level (a tab, which the expansion turns into
/// the editor's indentation) deeper than it was relative to the first line. The replaced text
/// starts after the first line's indentation and ends before the last line's terminator.
/// </remarks>
public static class SelectionSurround
{
    /// <summary>Where a surround template puts the selected lines.</summary>
    public const string SelectionMarker = "$selected$";

    /// <summary>Expand <paramref name="Template"/> in place of <paramref name="Length"/> characters
    /// at <paramref name="Offset"/>.</summary>
    public readonly record struct Expansion(int Offset, int Length, string Template);

    // shortcut: the selected text goes into the snippet template as it is, so a "${1}" written in
    // the code itself would read as a snippet field; escape it if that ever shows up.
    public static Expansion Compute(string text, int selectionStart, int selectionEnd, string template)
    {
        if (selectionEnd < selectionStart) (selectionStart, selectionEnd) = (selectionEnd, selectionStart);
        selectionStart = Math.Clamp(selectionStart, 0, text.Length);
        selectionEnd = Math.Clamp(selectionEnd, 0, text.Length);

        var lines = LineCommentToggle.Lines(text);
        var first = LineCommentToggle.LineAt(lines, selectionStart);
        var last = LineCommentToggle.LineAt(lines, selectionEnd);
        if (last > first && selectionEnd == lines[last].Start) last--;

        var indentEnd = lines[first].Start;
        while (indentEnd < lines[first].End && text[indentEnd] is ' ' or '\t') indentEnd++;
        var indent = text[lines[first].Start..indentEnd];

        var body = new List<string>(last - first + 1);
        for (var i = first; i <= last; i++)
        {
            var line = text[lines[i].Start..lines[i].End];
            line = line.StartsWith(indent, StringComparison.Ordinal) ? line[indent.Length..] : line.TrimStart(' ', '\t');
            body.Add(line.Trim().Length == 0 ? "" : "\t" + line);
        }

        return new Expansion(indentEnd, lines[last].End - indentEnd,
            template.Replace(SelectionMarker, string.Join("\n", body), StringComparison.Ordinal));
    }
}
