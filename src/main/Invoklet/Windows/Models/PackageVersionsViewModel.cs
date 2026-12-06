using System.Collections.ObjectModel;
using System.Reactive;
using Invoklet.Contracts;
using Invoklet.Services;
using ReactiveUI;

namespace Invoklet.Windows.Models;

// The version picker of the package card. Versions known without the network (the script's own value, the
// list row's and the cached one) show at once and always stay selectable; the source's versions follow when
// they arrive, filtered by Include Prerelease. An answer for a package no longer shown is dropped.
public sealed class PackageVersionsViewModel : ReactiveObject, IDisposable
{
    private readonly IPackageSearchService _search;
    private readonly Func<List<string>> _knownVersions;
    private readonly LatestRequest _request = new();

    private string? _id;
    // The source's versions of the package, before the prerelease filter.
    private IReadOnlyList<string>? _serverVersions;
    private bool _includePrerelease;
    private string? _selected;
    private bool _isLoading;
    private string? _error;
    private bool _showing;
    // While the bound collection is rebuilt the view pushes a null selection back; ignore it.
    private bool _rebuilding;
    private bool _disposed;

    // knownVersions: the offline versions of the package currently shown, read again on every rebuild.
    public PackageVersionsViewModel(IPackageSearchService search, Func<List<string>> knownVersions)
    {
        _search = search;
        _knownVersions = knownVersions;
        RetryCommand = ReactiveCommand.Create(Load, this.WhenAnyValue(x => x.HasError));
    }

    // The user picked another version; not raised when a new package is shown.
    public event Action? SelectionChanged;

    public ObservableCollection<string> Items { get; } = [];

    public string? Selected
    {
        get => _selected;
        set
        {
            if (_rebuilding) return;
            var changed = !string.Equals(_selected, value, StringComparison.Ordinal);
            this.RaiseAndSetIfChanged(ref _selected, value);
            if (changed && !_showing) SelectionChanged?.Invoke();
        }
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set => this.RaiseAndSetIfChanged(ref _isLoading, value);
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

    public ReactiveCommand<Unit, Unit> RetryCommand { get; }

    // Awaited by tests; the UI never needs it.
    internal Task Pending { get; private set; } = Task.CompletedTask;

    internal bool IncludePrerelease
    {
        get => _includePrerelease;
        set
        {
            if (_includePrerelease == value) return;
            _includePrerelease = value;
            if (_serverVersions is null || _id is null) return;
            ReplaceVersions(ComposeVersions());
            SelectFirstIfNone();
        }
    }

    // A different package: its versions replace the old list entirely, preferred (or the first known) is selected.
    internal void Show(string? id, string? preferred)
    {
        _id = id;
        _serverVersions = null;
        var known = id is null ? [] : _knownVersions();
        _selected = null;
        ReplaceVersions(known);
        _showing = true;
        try { Selected = preferred ?? known.FirstOrDefault(); }
        finally { _showing = false; }
        Load();
    }

    // SemVer: a "-" before any "+build" metadata marks a prerelease.
    internal static bool IsPrerelease(string version)
    {
        var plus = version.IndexOf('+');
        return (plus < 0 ? version : version[..plus]).Contains('-');
    }

    // Known versions always stay selectable (first, when the server doesn't list them); server versions
    // follow Include Prerelease, newest first.
    private List<string> ComposeVersions()
    {
        var server = _serverVersions ?? [];
        var known = _knownVersions();
        var extras = known.Where(v => !server.Contains(v, StringComparer.OrdinalIgnoreCase));
        var visibleServer = server.Where(v =>
            IncludePrerelease || !IsPrerelease(v) || known.Contains(v, StringComparer.OrdinalIgnoreCase));
        return extras.Concat(visibleServer).ToList();
    }

    private void SelectFirstIfNone()
    {
        if (Selected is null && Items.Count > 0)
            Selected = Items[0];
    }

    // Never removes the selected version: a ComboBox whose selected item is cleared out from under it
    // drops the selection and doesn't pick it back up. Everything else is removed and the new list
    // is built around the kept item.
    private void ReplaceVersions(IReadOnlyList<string> versions)
    {
        var keep = Selected;
        var desired = versions.ToList();
        if (keep is not null && !desired.Contains(keep, StringComparer.Ordinal))
            desired.Insert(0, keep);

        _rebuilding = true;
        try
        {
            for (var i = Items.Count - 1; i >= 0; i--)
                if (!string.Equals(Items[i], keep, StringComparison.Ordinal))
                    Items.RemoveAt(i);

            for (var i = 0; i < desired.Count; i++)
                if (i >= Items.Count || !string.Equals(Items[i], desired[i], StringComparison.Ordinal))
                    Items.Insert(i, desired[i]);
        }
        finally
        {
            _rebuilding = false;
        }

        this.RaisePropertyChanged(nameof(Selected));
    }

    private bool IsCurrent(int generation) => !_disposed && _request.IsCurrent(generation);

    private void Load()
    {
        var generation = _request.Invalidate();

        Error = null;
        if (_id is null)
        {
            IsLoading = false;
            Pending = Task.CompletedTask;
            return;
        }

        Pending = LoadAsync(_id, generation, _request.NewToken());
    }

    private async Task LoadAsync(string id, int generation, CancellationToken ct)
    {
        IsLoading = true;

        IReadOnlyList<string> versions;
        try
        {
            versions = await Task.Run(() => _search.GetVersionsAsync(id, ct), CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Known versions stay selectable — a failed lookup never blocks adding them.
            if (!IsCurrent(generation)) return;
            Error = $"Couldn't load versions: {ex.Message}";
            IsLoading = false;
            return;
        }

        if (!IsCurrent(generation)) return;

        _serverVersions = versions;
        ReplaceVersions(ComposeVersions());
        SelectFirstIfNone();
        IsLoading = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _request.Dispose();
        RetryCommand.Dispose();
    }
}
