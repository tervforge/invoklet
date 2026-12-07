using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using Invoklet.Contracts;
using Invoklet.Services;
using ReactiveUI;

namespace Invoklet.Windows.Models;

// The online column of the packages tab: the search box, the package source, paging and the result list. Each
// search carries the generation it started in; a late answer from an older one (even from a service that ignores
// its CancellationToken) is dropped. Rows show whether the script already has the package, which the owner tells.
public sealed class PackageSearchViewModel : ReactiveObject, IDisposable
{
    private readonly INuGetSourceStore _sources;
    private readonly PackageSearchRunner _runner;
    private readonly Func<string, string?> _scriptVersionOf;
    private readonly Func<bool> _canEdit;
    private readonly LatestRequest _request = new();
    private readonly CompositeDisposable _disposables = new();

    // The results and the query/page they belong to.
    private IReadOnlyList<PackageSearchResult> _results = [];
    private string? _query;
    private int _skip;
    private bool _hasNextPage;

    // While a bound collection is rebuilt the view pushes a null selection back; ignore it and
    // re-assert the VM's own selection afterwards.
    private bool _rebuilding;
    private bool _rebuildingSources;

    private string _searchText = "";
    private bool _includePrerelease;
    private PackageSourceOption _selectedSourceOption = PackageSourceOption.AllSources;
    private string? _sourcesError;
    private bool _isSearching;
    private string? _searchError;
    private string? _message;
    private PackageListItemViewModel? _selectedPackage;
    private bool _disposed;

    // scriptVersionOf: the script's version of a package, or null when the script doesn't have it;
    // canEdit: whether rows may offer Add/Update/Remove (a script is loaded).
    public PackageSearchViewModel(IPackageSearchService search, INuGetSourceStore sources, TimeSpan debounce,
        Func<string, string?> scriptVersionOf, Func<bool> canEdit)
    {
        _sources = sources;
        _runner = new PackageSearchRunner(search, debounce);
        _scriptVersionOf = scriptVersionOf;
        _canEdit = canEdit;

        ClearSearchCommand = ReactiveCommand.Create(() => { SearchText = ""; }).DisposeWith(_disposables);
        RetrySearchCommand = ReactiveCommand.Create(() => TriggerSearch(immediate: true, resetPage: false),
            this.WhenAnyValue(x => x.HasSearchError)).DisposeWith(_disposables);
        NextPageCommand = ReactiveCommand.Create(NextPage, this.WhenAnyValue(x => x.HasNextPage))
            .DisposeWith(_disposables);
        PreviousPageCommand = ReactiveCommand.Create(PreviousPage, this.WhenAnyValue(x => x.HasPreviousPage))
            .DisposeWith(_disposables);
    }

    // A row was picked in this list.
    public event Action<PackageListItemViewModel>? PackageSelected;

    // Replaced as a whole on every rebuild (one change notification), never edited item by item.
    public IReadOnlyList<PackageListItemViewModel> Packages { get; private set; } = [];
    public bool HasPackages => Packages.Count > 0;

    public string SearchText
    {
        get => _searchText;
        set
        {
            value ??= "";
            if (_searchText == value) return;
            this.RaiseAndSetIfChanged(ref _searchText, value);
            this.RaisePropertyChanged(nameof(HasSearchText));
            TriggerSearch(immediate: false);
        }
    }

    public bool HasSearchText => SearchText.Length > 0;

    // Set by the owner, which also filters versions by it.
    internal bool IncludePrerelease
    {
        get => _includePrerelease;
        set
        {
            if (_includePrerelease == value) return;
            _includePrerelease = value;
            TriggerSearch(immediate: true);
        }
    }

    public ObservableCollection<PackageSourceOption> SourceOptions { get; } = [];

    // The configure item is never selected here — the view opens the configurator instead and puts
    // the previous source back.
    public PackageSourceOption SelectedSourceOption
    {
        get => _selectedSourceOption;
        set
        {
            if (_rebuildingSources || value is null || value.IsConfigure || ReferenceEquals(value, _selectedSourceOption))
                return;
            this.RaiseAndSetIfChanged(ref _selectedSourceOption, value);
            TriggerSearch(immediate: true);
        }
    }

    // Failure to read Invoklet's NuGet.Config; search then has no named sources to offer.
    public string? SourcesError
    {
        get => _sourcesError;
        private set
        {
            this.RaiseAndSetIfChanged(ref _sourcesError, value);
            this.RaisePropertyChanged(nameof(HasSourcesError));
        }
    }

    public bool HasSourcesError => SourcesError is not null;

    public bool IsSearching
    {
        get => _isSearching;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isSearching, value);
            this.RaisePropertyChanged(nameof(ShowSearchProgress));
            this.RaisePropertyChanged(nameof(ShowLoader));
        }
    }

    public bool ShowSearchProgress => IsSearching;

    // The loader in place of the list: a search runs and there is nothing (current) to show —
    // a first search, or a page change, which drops the old page right away.
    public bool ShowLoader => IsSearching && Packages.Count == 0;

    // Failure of the search, with Retry.
    public string? SearchError
    {
        get => _searchError;
        private set
        {
            this.RaiseAndSetIfChanged(ref _searchError, value);
            this.RaisePropertyChanged(nameof(HasSearchError));
        }
    }

    public bool HasSearchError => SearchError is not null;

    // Informational state of the list (idle / searching / nothing found); never an error.
    public string? Message
    {
        get => _message;
        private set
        {
            this.RaiseAndSetIfChanged(ref _message, value);
            this.RaisePropertyChanged(nameof(ShowMessage));
        }
    }

    public bool ShowMessage => Message is not null;

    public bool HasPreviousPage => _skip > 0 && _query is not null;
    public bool HasNextPage => _hasNextPage && _query is not null;

    public PackageListItemViewModel? SelectedPackage
    {
        get => _selectedPackage;
        set
        {
            if (_rebuilding) return;
            this.RaiseAndSetIfChanged(ref _selectedPackage, value);
            if (value is not null) PackageSelected?.Invoke(value);
        }
    }

    public ReactiveCommand<Unit, Unit> ClearSearchCommand { get; }
    public ReactiveCommand<Unit, Unit> RetrySearchCommand { get; }
    public ReactiveCommand<Unit, Unit> NextPageCommand { get; }
    public ReactiveCommand<Unit, Unit> PreviousPageCommand { get; }

    // Awaited by tests; the UI never needs it.
    internal Task Pending { get; private set; } = Task.CompletedTask;

    // What the current results say about a package, if they list it.
    internal PackageSearchResult? FindResult(string id)
        => _results.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));

    // The script's packages changed: rows follow without a rebuild.
    internal void RefreshScriptState()
    {
        foreach (var item in Packages)
        {
            item.ScriptVersion = _scriptVersionOf(item.Id);
            item.IsEditable = _canEdit();
        }
    }

    internal void ClearSelection()
    {
        if (_selectedPackage is null) return;
        _selectedPackage = null;
        this.RaisePropertyChanged(nameof(SelectedPackage));
    }

    // Re-reads Invoklet's NuGet.Config (after the configurator saved it, or on open). Keeps the selected
    // source when it is still enabled, otherwise falls back to "All sources", and re-runs the search.
    internal void ReloadSources()
    {
        var previous = _selectedSourceOption.SourceName;

        IReadOnlyList<NuGetSource> sources;
        try
        {
            sources = _sources.Load() ?? [];
            SourcesError = null;
        }
        catch (Exception ex)
        {
            sources = [];
            SourcesError = $"Couldn't read the package source configuration: {ex.Message}";
        }

        _rebuildingSources = true;
        try
        {
            SourceOptions.Clear();
            SourceOptions.Add(PackageSourceOption.AllSources);
            foreach (var source in sources.Where(s => s.IsEnabled))
                SourceOptions.Add(PackageSourceOption.ForSource(source.Name));
            SourceOptions.Add(PackageSourceOption.Configure);
        }
        finally
        {
            _rebuildingSources = false;
        }

        _selectedSourceOption = previous is null
            ? PackageSourceOption.AllSources
            : SourceOptions.FirstOrDefault(o => string.Equals(o.SourceName, previous, StringComparison.OrdinalIgnoreCase))
              ?? PackageSourceOption.AllSources;
        this.RaisePropertyChanged(nameof(SelectedSourceOption));

        if (SearchText.Trim().Length > 0)
            TriggerSearch(immediate: true);
        else
            UpdateState();
    }

    // The configurator's ViewModel, over the same store this column searches with.
    internal NuGetSourcesWindowViewModel CreateSourcesEditor() => new(_sources);

    // Enter in the search box: skip the debounce.
    public void SearchNow()
    {
        if (!_disposed)
            TriggerSearch(immediate: true);
    }

    private void Rebuild()
    {
        var selectedId = _selectedPackage?.Id;
        _rebuilding = true;
        try
        {
            Packages = _results
                .Select(r => new PackageListItemViewModel(r.Id, r.Version, r.Description, r.TotalDownloads,
                    _scriptVersionOf(r.Id), _canEdit()))
                .ToList();
            this.RaisePropertyChanged(nameof(Packages));
            this.RaisePropertyChanged(nameof(HasPackages));
            this.RaisePropertyChanged(nameof(ShowLoader));
        }
        finally
        {
            _rebuilding = false;
        }

        _selectedPackage = selectedId is null
            ? null
            : Packages.FirstOrDefault(p => string.Equals(p.Id, selectedId, StringComparison.OrdinalIgnoreCase));
        this.RaisePropertyChanged(nameof(SelectedPackage));
        UpdateState();
    }

    private void UpdateState()
    {
        var query = SearchText.Trim();
        Message =
            SearchError is not null && !IsSearching ? null
            : ShowLoader ? null // the loader says it
            : query.Length == 0 ? $"Type a package name to search {DescribeSelectedSource()}."
            : Packages.Count == 0 && _query == query ? $"No packages found for \"{query}\"."
            : null;
        this.RaisePropertyChanged(nameof(HasNextPage));
        this.RaisePropertyChanged(nameof(HasPreviousPage));
    }

    private string DescribeSelectedSource() => SelectedSourceOption.SourceName is { } name
        ? $"\"{name}\""
        : "all enabled package sources";

    private void NextPage()
    {
        if (!HasNextPage) return;
        _skip += PackageSearchOptions.DefaultPageSize;
        ClearPageForLoading();
        TriggerSearch(immediate: true, resetPage: false);
    }

    private void PreviousPage()
    {
        if (!HasPreviousPage) return;
        _skip = Math.Max(0, _skip - PackageSearchOptions.DefaultPageSize);
        ClearPageForLoading();
        TriggerSearch(immediate: true, resetPage: false);
    }

    // The old page must not stay on screen while the next one loads: empty the list (the loader shows)
    // and disable paging until the new page arrives, so a second click can't skip a page blindly.
    private void ClearPageForLoading()
    {
        _results = [];
        _query = null;
        _hasNextPage = false;
        Rebuild();
    }

    private bool IsCurrent(int generation) => !_disposed && _request.IsCurrent(generation);

    // Cancels the pending search and makes any late answer from it stale, even from a service
    // that ignores the token.
    private int Invalidate()
    {
        var generation = _request.Invalidate();
        IsSearching = false;
        Pending = Task.CompletedTask;
        return generation;
    }

    // A new query, source or prerelease setting starts again from the first page.
    private void TriggerSearch(bool immediate, bool resetPage = true)
    {
        var generation = Invalidate();
        if (resetPage)
            _skip = 0;

        var query = SearchText.Trim();
        if (query.Length == 0)
        {
            _results = [];
            _query = null;
            _hasNextPage = false;
            SearchError = null;
            Rebuild();
            return;
        }

        var options = new PackageSearchOptions(SelectedSourceOption.SourceName, IncludePrerelease, _skip);
        Pending = SearchAsync(query, options, generation, immediate, _request.NewToken());
    }

    private async Task SearchAsync(string query, PackageSearchOptions options, int generation, bool immediate,
        CancellationToken ct)
    {
        var outcome = await _runner.RunAsync(query, options, immediate, () => IsCurrent(generation), () =>
        {
            SearchError = null;
            IsSearching = true;
            UpdateState();
        }, ct);
        if (outcome is null) return;

        _results = outcome.Page.Results;
        _query = query;
        _hasNextPage = outcome.Page.HasMore;
        SearchError = outcome.Error;
        IsSearching = false;
        Rebuild();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _request.Dispose();
        _disposables.Dispose();
    }
}
