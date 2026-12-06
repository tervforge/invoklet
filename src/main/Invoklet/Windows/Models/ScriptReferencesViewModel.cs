using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Invoklet.Format.MdRun;
using Invoklet.Services;
using ReactiveUI;

namespace Invoklet.Windows.Models;

// The References tab of Dependencies: the assemblies the script references, stored exactly as entered (macros and
// relative paths kept); nothing is compiled or copied here. Edits are a draft, applied with the dialog's other
// changes (ApplyTo).
public sealed class ScriptReferencesViewModel : ReactiveObject, IDisposable
{
    private static readonly HashSet<string> ProjectFileExtensions =
        new([".csproj", ".vbproj", ".fsproj"], StringComparer.OrdinalIgnoreCase);

    private MdRunFrontMatter? _original;
    private string _newReference = "";
    private string? _error;
    private DependencyEntryViewModel? _selected;

    public ScriptReferencesViewModel()
    {
        Items.CollectionChanged += (_, _) =>
        {
            this.RaisePropertyChanged(nameof(HasItems));
            this.RaisePropertyChanged(nameof(ShowEmptyHint));
        };
        AddCommand = ReactiveCommand.Create(AddFromInput, this.WhenAnyValue(x => x.IsEnabled));
    }

    internal event Action? Edited;

    /// <summary>A script is open: references can be edited.</summary>
    public bool IsEnabled => _original is not null;

    public ObservableCollection<DependencyEntryViewModel> Items { get; } = [];
    public bool HasItems => Items.Count > 0;
    public bool ShowEmptyHint => IsEnabled && !HasItems;

    public string NewReference
    {
        get => _newReference;
        set
        {
            this.RaiseAndSetIfChanged(ref _newReference, value ?? "");
            Error = null;
        }
    }

    public string? Error
    {
        get => _error;
        internal set
        {
            this.RaiseAndSetIfChanged(ref _error, value);
            this.RaisePropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => Error is not null;

    public DependencyEntryViewModel? Selected
    {
        get => _selected;
        set => this.RaiseAndSetIfChanged(ref _selected, value);
    }

    public ReactiveCommand<Unit, Unit> AddCommand { get; }

    internal void Load(MdRunFrontMatter? fm)
    {
        _original = fm;
        Items.Clear();
        foreach (var value in fm?.References ?? []) Items.Add(new DependencyEntryViewModel(value, Remove));
        Error = null;
        this.RaisePropertyChanged(nameof(IsEnabled));
        this.RaisePropertyChanged(nameof(ShowEmptyHint));
    }

    internal bool HasChanges =>
        _original is { } fm && !(fm.References ?? []).SequenceEqual(Items.Select(r => r.Value), StringComparer.Ordinal);

    internal void ApplyTo(MdRunFrontMatter fm) => fm.References = DependencyDraft.CopyBack(fm.References, Items.Select(e => e.Value));

    internal bool Add(string? value)
    {
        if (!IsEnabled) return false;

        var reference = value?.Trim() ?? "";
        if (reference.Length == 0)
        {
            Error = "Enter the path to a .dll.";
            return false;
        }

        // Scripts compile in-process with Roslyn (no MSBuild), which can't build another project;
        // project references are to be redesigned.
        if (ProjectFileExtensions.Contains(Path.GetExtension(reference)))
        {
            Error = "Project references aren't supported. Reference the project's built .dll instead.";
            return false;
        }

        if (Items.Any(r => string.Equals(r.Value, reference, StringComparison.Ordinal)))
        {
            Error = $"\"{reference}\" is already referenced.";
            return false;
        }

        Items.Add(new DependencyEntryViewModel(reference, Remove));
        Error = null;
        Edited?.Invoke();
        return true;
    }

    private void AddFromInput()
    {
        if (Add(NewReference))
            NewReference = "";
    }

    private void Remove(DependencyEntryViewModel entry)
    {
        if (!IsEnabled) return;
        Items.Remove(entry);
        Edited?.Invoke();
    }

    public void Dispose()
    {
        foreach (var entry in Items) entry.RemoveCommand.Dispose();
        AddCommand.Dispose();
    }
}
