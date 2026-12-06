using Invoklet.Format.MdRun;
using Invoklet.Services;
using ReactiveUI;

namespace Invoklet.Windows.Models;

// The Namespace Imports tab of Dependencies: the script's `namespaces:`, edited as plain text, one namespace per line;
// parsed on every edit (for the inline error) and when comparing or applying. Edits are a draft, applied with the
// dialog's other changes (ApplyTo).
public sealed class ScriptNamespacesViewModel : ReactiveObject
{
    private MdRunFrontMatter? _original;
    private string _text = "";
    private string? _error;

    internal event Action? Edited;

    /// <summary>A script is open: its imports can be edited.</summary>
    public bool IsEnabled => _original is not null;

    public string Text
    {
        get => _text;
        set
        {
            this.RaiseAndSetIfChanged(ref _text, value ?? "");
            Error = Parse(_text).Error;
            Edited?.Invoke();
        }
    }

    public string? Error
    {
        get => _error;
        private set
        {
            this.RaiseAndSetIfChanged(ref _error, value);
            this.RaisePropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => Error is not null;

    internal void Load(MdRunFrontMatter? fm)
    {
        _original = fm;
        _text = fm?.Namespaces is { Count: > 0 } namespaces ? string.Join(Environment.NewLine, namespaces) : "";
        Error = null;
        this.RaisePropertyChanged(nameof(Text));
        this.RaisePropertyChanged(nameof(IsEnabled));
    }

    internal bool HasChanges =>
        _original is { } fm && !(fm.Namespaces ?? []).SequenceEqual(Parse(_text).Names, StringComparer.Ordinal);

    internal void ApplyTo(MdRunFrontMatter fm) => fm.Namespaces = DependencyDraft.CopyBack(fm.Namespaces, Parse(_text).Names);

    private static readonly string[] ImportPrefixes = ["global using ", "using ", "Imports "];

    // One namespace per line. Deliberately no identifier grammar (namespaces are case-sensitive and
    // may use @-escapes): blank lines are skipped, a pasted `using X;` / `global using X;` /
    // `Imports X` is reduced to the name, exact duplicates collapse, and only a line still containing
    // whitespace is rejected.
    internal static (List<string> Names, string? Error) Parse(string text)
    {
        var names = new List<string>();
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.EndsWith(';')) line = line[..^1].TrimEnd();
            foreach (var prefix in ImportPrefixes)
            {
                if (!line.StartsWith(prefix, StringComparison.Ordinal)) continue;
                line = line[prefix.Length..].TrimStart();
                break;
            }

            if (line.Length == 0) continue;
            if (line.Any(char.IsWhiteSpace))
                return (names, $"\"{line}\" is not a namespace. Enter one namespace per line, e.g. System.Text.Json.");
            if (!names.Contains(line, StringComparer.Ordinal))
                names.Add(line);
        }
        return (names, null);
    }
}
