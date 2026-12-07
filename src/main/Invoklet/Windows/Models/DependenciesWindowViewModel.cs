using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Disposables;
using Invoklet.Contracts;
using Invoklet.Contracts.Connections;
using Invoklet.Format.MdRun;
using Invoklet.Secrets;
using Invoklet.Services;
using Invoklet.Services.Connections;
using Invoklet.Shared;
using ReactiveUI;

namespace Invoklet.Windows.Models;

// ── Package list row ───────────────────────────────────────────────────────────

// One row of either package list (online results or the local column). Its Add/Update/Remove
// buttons bind to the window VM's AddRowCommand/UpdateRowCommand/RemoveRowCommand with the row as
// the parameter — not commands per row: a local cache can hold hundreds of packages, and creating
// three ReactiveCommands per row on every list rebuild stalled the UI. Version is what the row offers: the latest version from the search
// result, the locally cached one, or — for the script's own packages — the script's version.
public sealed class PackageListItemViewModel : ReactiveObject
{
    private string? _scriptVersion;
    private bool _isEditable;

    public string Id { get; }
    public string Version { get; }
    public string Description { get; }
    public long TotalDownloads { get; }
    public bool HasDescription => Description.Length > 0;

    // The version this package has in the dialog's draft, or null when it isn't in the script.
    public string? ScriptVersion
    {
        get => _scriptVersion;
        set
        {
            this.RaiseAndSetIfChanged(ref _scriptVersion, value);
            RaiseStateChanged();
        }
    }

    // False while no script is open: rows still browse, but offer no actions.
    public bool IsEditable
    {
        get => _isEditable;
        set
        {
            this.RaiseAndSetIfChanged(ref _isEditable, value);
            RaiseStateChanged();
        }
    }

    public bool IsInScript => ScriptVersion is not null;
    public bool CanAdd => IsEditable && !IsInScript;
    public bool CanUpdate => IsEditable && IsInScript && Version.Length > 0
                             && !string.Equals(ScriptVersion, Version, StringComparison.OrdinalIgnoreCase);
    public bool CanRemove => IsEditable && IsInScript;

    public string InScriptLabel => ScriptVersion is null || ScriptVersion == Version
        ? "In script"
        : $"In script: {ScriptVersion}";

    public string UpdateLabel => $"Use {Version} in the script (currently {ScriptVersion})";

    internal PackageListItemViewModel(string id, string version, string description, long totalDownloads,
        string? scriptVersion, bool isEditable)
    {
        Id = id;
        Version = version;
        Description = description;
        TotalDownloads = totalDownloads;
        _scriptVersion = scriptVersion;
        _isEditable = isEditable;
    }

    private void RaiseStateChanged()
    {
        this.RaisePropertyChanged(nameof(IsInScript));
        this.RaisePropertyChanged(nameof(CanAdd));
        this.RaisePropertyChanged(nameof(CanUpdate));
        this.RaisePropertyChanged(nameof(CanRemove));
        this.RaisePropertyChanged(nameof(InScriptLabel));
        this.RaisePropertyChanged(nameof(UpdateLabel));
    }

    internal static string FormatDownloads(long n) => n switch
    {
        >= 1_000_000_000 => $"{n / 1_000_000_000.0:F1}B",
        >= 1_000_000 => $"{n / 1_000_000.0:F1}M",
        >= 1_000 => $"{n / 1_000.0:F0}K",
        _ => n.ToString("N0")
    };
}

// ── Package source selector item ───────────────────────────────────────────────

// An entry of the source ComboBox under the online list: "All sources", one enabled source, or the
// "(configure sources...)" command item that opens NuGetSourcesWindow (handled by the view).
public sealed class PackageSourceOption
{
    public string Label { get; }
    public string? SourceName { get; }
    public bool IsConfigure { get; }

    private PackageSourceOption(string label, string? sourceName, bool isConfigure)
    {
        Label = label;
        SourceName = sourceName;
        IsConfigure = isConfigure;
    }

    public static PackageSourceOption AllSources { get; } = new("All sources", null, false);
    public static PackageSourceOption Configure { get; } = new("(configure sources...)", null, true);
    internal static PackageSourceOption ForSource(string name) => new(name, name, false);

    public override string ToString() => Label;
}

// ── References row ─────────────────────────────────────────────────────────────

public sealed class DependencyEntryViewModel
{
    public string Value { get; }
    public string RemoveLabel => $"Remove {Value}";
    public ReactiveCommand<Unit, Unit> RemoveCommand { get; }

    internal DependencyEntryViewModel(string value, Action<DependencyEntryViewModel> remove)
    {
        Value = value;
        RemoveCommand = ReactiveCommand.Create(() => remove(this));
    }
}

// ── Main ViewModel ─────────────────────────────────────────────────────────────

// Edits a draft copy of the script's packages/references/namespaces. The MdRunFrontMatter passed to
// SetFrontMatter is never touched until ApplyChanges (the window's OK button); Cancel/Escape/closing
// the window simply drops the draft. MainWindowViewModel.DependenciesWindowClosed then lets the
// editor tab notice a real metadata change, mark itself dirty, save and refresh IntelliSense.
//
// Packages tab, modeled on LINQPad's NuGet Manager: a local column (the script's packages, then the
// local package cache, with its own filter), an online column (search in the selected source, paged)
// and a details column (Include Prerelease, versions, Add/Update/Remove). Selecting a row in either
// list shows it in the details column.
public class DependenciesWindowViewModel : ViewModelBase, IDisposable
{
    // Debounce before firing a NuGet search after the user stops typing — avoids a request (and a
    // list rebuild) per keystroke. 500ms: short pauses mid-word don't count as
    // "finished typing"; Enter still searches immediately (SearchNow).
    private static readonly TimeSpan DefaultSearchDebounce = TimeSpan.FromMilliseconds(500);

    private readonly ILocalPackageCacheService _cache;
    private readonly CompositeDisposable _disposables = new();

    private MdRunFrontMatter? _original;
    private readonly DependencyDraft _draft = new();
    private string? _targetSdk;
    private bool _applied;
    private bool _disposed;

    // The local cache is read once (Retry re-reads).
    private IReadOnlyList<CachedPackageInfo>? _cachedPackages;
    private bool _cacheLoadAttempted;


    // While a bound collection is rebuilt the view pushes a null selection back; ignore it and
    // re-assert the VM's own selection afterwards.
    private bool _rebuildingLocal;

    private string _localFilter = "";
    private bool _includePrerelease;
    private string? _localMessage;
    private string? _localError;
    private PackageListItemViewModel? _selectedLocalPackage;
    private PackageListItemViewModel? _selectedPackage;
    private string? _detailsId;
    private string? _selectedScriptVersion;
    private bool _hasChanges;

    // ── Script / draft ─────────────────────────────────────────────────────────

    public bool HasFrontMatter => _original is not null;

    public bool HasChanges
    {
        get => _hasChanges;
        private set
        {
            this.RaiseAndSetIfChanged(ref _hasChanges, value);
            this.RaisePropertyChanged(nameof(CanApply));
        }
    }

    // The Save button: something changed and nothing blocks applying it.
    public bool CanApply => HasChanges && !Namespaces.HasError && !Arguments.HasError;

    // ── Online column ──────────────────────────────────────────────────────────

    /// <summary>The online column: search, package source, paging and results.</summary>
    public PackageSearchViewModel Online { get; }

    public bool IncludePrerelease
    {
        get => _includePrerelease;
        set
        {
            if (_includePrerelease == value) return;
            this.RaiseAndSetIfChanged(ref _includePrerelease, value);
            Versions.IncludePrerelease = value;
            Online.IncludePrerelease = value;
        }
    }

    // ── Local column ───────────────────────────────────────────────────────────

    // Replaced as a whole on every rebuild: Clear + one Add per cached package raised hundreds of
    // collection notifications, each re-laid-out by the ListBox.
    public IReadOnlyList<PackageListItemViewModel> LocalPackages { get; private set; } = [];
    public bool HasLocalPackages => LocalPackages.Count > 0;

    public string LocalFilter
    {
        get => _localFilter;
        set
        {
            value ??= "";
            if (_localFilter == value) return;
            this.RaiseAndSetIfChanged(ref _localFilter, value);
            RebuildLocal();
        }
    }

    public string? LocalMessage
    {
        get => _localMessage;
        private set
        {
            this.RaiseAndSetIfChanged(ref _localMessage, value);
            this.RaisePropertyChanged(nameof(ShowLocalMessage));
        }
    }

    public bool ShowLocalMessage => LocalMessage is not null;

    // Failure to read the local package cache, with Retry; the script's own packages still show.
    public string? LocalError
    {
        get => _localError;
        private set
        {
            this.RaiseAndSetIfChanged(ref _localError, value);
            this.RaisePropertyChanged(nameof(HasLocalError));
        }
    }

    public bool HasLocalError => LocalError is not null;

    public PackageListItemViewModel? SelectedLocalPackage
    {
        get => _selectedLocalPackage;
        set
        {
            if (_rebuildingLocal) return;
            this.RaiseAndSetIfChanged(ref _selectedLocalPackage, value);
            if (value is null) return;
            Online.ClearSelection();
            SetSelectedPackage(value);
        }
    }

    // ── Package details ────────────────────────────────────────────────────────

    // The row shown in the details column — the last one selected in either list.
    public PackageListItemViewModel? SelectedPackage => _selectedPackage;

    public bool HasSelection => SelectedPackage is not null;
    public string DetailsTitle => SelectedPackage?.Id ?? "";

    public string DetailsDescription => SelectedPackage is { HasDescription: true } p
        ? p.Description
        : "No description available.";

    public string DetailsDownloads => SelectedPackage is { TotalDownloads: > 0 } p
        ? $"{PackageListItemViewModel.FormatDownloads(p.TotalDownloads)} downloads"
        : "";

    public bool HasDetailsDownloads => DetailsDownloads.Length > 0;

    public string? SelectedScriptVersion
    {
        get => _selectedScriptVersion;
        private set
        {
            this.RaiseAndSetIfChanged(ref _selectedScriptVersion, value);
            this.RaisePropertyChanged(nameof(IsSelectedInScript));
            this.RaisePropertyChanged(nameof(PackageStatusText));
        }
    }

    public bool IsSelectedInScript => SelectedScriptVersion is not null;

    public string PackageStatusText => SelectedScriptVersion is { } v
        ? $"In this script: {v}"
        : "Not in this script";


    /// <summary>The package card's version picker.</summary>
    public PackageVersionsViewModel Versions { get; }

    // ── Package metadata: dependencies, license, project page ─────────────────

    public PackageMetadataViewModel Metadata { get; }

    private void LoadDetails() => Metadata.Load(_detailsId, Versions.Selected);

    // Awaited by tests; the UI never needs them.
    internal Task PendingSearch => Online.Pending;
    internal Task PendingVersions => Versions.Pending;
    internal Task PendingDetails => Metadata.Pending;

    // ── Compilation ────────────────────────────────────────────────────────────

    // C# only: Visual Basic has no unsafe code, so its scripts get no such option.
    public bool HasUnsafeOption => _original?.Language == MdRunLanguage.CSharp;

    /// <summary>The Connections tab: the script's <c>connections:</c>.</summary>
    public ScriptConnectionsViewModel Connections { get; }

    /// <summary>The References tab: the assemblies the script references.</summary>
    public ScriptReferencesViewModel References { get; } = new();

    /// <summary>The Namespace Imports tab: the script's <c>namespaces:</c>.</summary>
    public ScriptNamespacesViewModel Namespaces { get; } = new();

    /// <summary>The Arguments tab: typed declarations, their named sets and the one runs use.</summary>
    public ScriptArgumentsViewModel Arguments { get; } = new();

    public bool AllowUnsafe
    {
        get => _allowUnsafe;
        set
        {
            this.RaiseAndSetIfChanged(ref _allowUnsafe, value);
            UpdateHasChanges();
        }
    }

    private bool _allowUnsafe;

    // ── Commands ───────────────────────────────────────────────────────────────

    public ReactiveCommand<Unit, Unit> RetryLocalCommand { get; }
    public ReactiveCommand<Unit, Unit> AddPackageCommand { get; }
    public ReactiveCommand<Unit, Unit> UpdatePackageCommand { get; }
    public ReactiveCommand<Unit, Unit> RemovePackageCommand { get; }
    public ReactiveCommand<PackageListItemViewModel, Unit> AddRowCommand { get; }
    public ReactiveCommand<PackageListItemViewModel, Unit> UpdateRowCommand { get; }
    public ReactiveCommand<PackageListItemViewModel, Unit> RemoveRowCommand { get; }

    // ── Constructor ────────────────────────────────────────────────────────────

    public DependenciesWindowViewModel(IPackageSearchService search, ILocalPackageCacheService cache,
        INuGetSourceStore sources, IConnectionStore? connections = null, ISecretStore? secrets = null,
        ConnectionDriverRegistry? connectionDrivers = null, ConnectionSchemas? connectionSchemas = null)
        : this(search, cache, sources, DefaultSearchDebounce, connections, secrets, connectionDrivers, connectionSchemas)
    {
    }

    internal DependenciesWindowViewModel(IPackageSearchService search, ILocalPackageCacheService cache,
        INuGetSourceStore sources, TimeSpan searchDebounce, IConnectionStore? connections = null, ISecretStore? secrets = null,
        ConnectionDriverRegistry? connectionDrivers = null, ConnectionSchemas? connectionSchemas = null)
    {
        Connections = new ScriptConnectionsViewModel(connections, secrets, connectionDrivers, connectionSchemas);
        Connections.UsePackages(
            () => new HashSet<string>(_draft.Packages.Select(p => p.Id), StringComparer.OrdinalIgnoreCase),
            (id, version) => AddPackage(id, version),
            RemovePackage, () => _targetSdk);
        Connections.Edited += UpdateHasChanges;
        Arguments.Edited += () =>
        {
            UpdateHasChanges();
            this.RaisePropertyChanged(nameof(CanApply));
        };
        Metadata = new PackageMetadataViewModel(search);
        Versions = new PackageVersionsViewModel(search, () => KnownVersions(SelectedPackage));
        Versions.SelectionChanged += LoadDetails;
        _cache = cache;
        Online = new PackageSearchViewModel(search, sources, searchDebounce, id => FindDraft(id)?.Version, () => HasFrontMatter);
        Online.PackageSelected += item =>
        {
            ClearLocalSelection();
            SetSelectedPackage(item);
        };

        References.Edited += UpdateHasChanges;
        Namespaces.Edited += () =>
        {
            UpdateHasChanges();
            this.RaisePropertyChanged(nameof(CanApply));
        };

        var hasFrontMatter = this.WhenAnyValue(x => x.HasFrontMatter);

        var canAdd = this.WhenAnyValue(
            x => x.HasFrontMatter, x => x.SelectedPackage, x => x.SelectedScriptVersion, x => x.Versions.Selected,
            (fm, selected, scriptVersion, version) =>
                fm && selected is not null && scriptVersion is null && !string.IsNullOrWhiteSpace(version));
        var canUpdate = this.WhenAnyValue(
            x => x.HasFrontMatter, x => x.SelectedPackage, x => x.SelectedScriptVersion, x => x.Versions.Selected,
            (fm, selected, scriptVersion, version) =>
                fm && selected is not null && scriptVersion is not null && !string.IsNullOrWhiteSpace(version)
                && !string.Equals(scriptVersion, version, StringComparison.Ordinal));
        var canRemove = this.WhenAnyValue(
            x => x.HasFrontMatter, x => x.SelectedPackage, x => x.SelectedScriptVersion,
            (fm, selected, scriptVersion) => fm && selected is not null && scriptVersion is not null);

        RetryLocalCommand = ReactiveCommand.Create(RetryLocal, this.WhenAnyValue(x => x.HasLocalError))
            .DisposeWith(_disposables);
        AddPackageCommand = ReactiveCommand.Create(AddSelectedPackage, canAdd).DisposeWith(_disposables);
        UpdatePackageCommand = ReactiveCommand.Create(UpdateSelectedPackage, canUpdate).DisposeWith(_disposables);
        RemovePackageCommand = ReactiveCommand.Create(RemoveSelectedPackage, canRemove).DisposeWith(_disposables);
        AddRowCommand = ReactiveCommand.Create<PackageListItemViewModel>(AddRowPackage).DisposeWith(_disposables);
        UpdateRowCommand = ReactiveCommand.Create<PackageListItemViewModel>(UpdateRowPackage).DisposeWith(_disposables);
        RemoveRowCommand = ReactiveCommand.Create<PackageListItemViewModel>(RemoveRowPackage).DisposeWith(_disposables);

        ReloadSources();
        RebuildLocal();
    }

    // ── Front matter / draft ───────────────────────────────────────────────────

    // Fed by the active tab's FrontMatter stream (WindowService.ShowDependenciesAsync), so it can go
    // null -> loaded while the dialog is open. Re-sending the same object keeps the draft and selection.
    public void SetFrontMatter(MdRunFrontMatter? fm)
    {
        if (_disposed || ReferenceEquals(fm, _original)) return;

        _original = fm;
        _applied = false;

        _draft.Load(fm);
        _targetSdk = fm?.TargetSdk.ToString();

        References.Load(fm);
        Namespaces.Load(fm);
        _allowUnsafe = fm?.AllowUnsafe ?? false;
        Connections.Load(fm);
        Arguments.Load(fm);

        this.RaisePropertyChanged(nameof(HasFrontMatter));
        this.RaisePropertyChanged(nameof(HasUnsafeOption));
        this.RaisePropertyChanged(nameof(AllowUnsafe));
        OnDraftPackagesChanged();
    }

    // Copies the draft's packages/references/namespaces/arguments (and, for C#, the unsafe setting) into the
    // original front matter — the only place it is ever mutated. Everything else on it (version,
    // language, kind, target SDK) is left alone. Applies at most once and only when something actually changed.
    public bool ApplyChanges()
    {
        // An invalid namespace line blocks applying (OK is disabled too) rather than being dropped.
        if (_disposed || _applied || _original is not { } fm || Namespaces.HasError || Arguments.HasError || !ComputeHasChanges()) return false;
        _applied = true;

        _draft.ApplyTo(fm);

        References.ApplyTo(fm);
        Namespaces.ApplyTo(fm);
        if (HasUnsafeOption) fm.AllowUnsafe = _allowUnsafe;
        fm.Connections = Connections.ToList();
        Arguments.ApplyTo(fm);
        return true;
    }

    private bool ComputeHasChanges()
    {
        if (_original is not { } fm) return false;

        return _draft.DiffersFrom(fm)
               || References.HasChanges
               || Namespaces.HasChanges
               || (HasUnsafeOption && fm.AllowUnsafe != _allowUnsafe)
               || Connections.HasChanges
               || Arguments.HasChanges;
    }

    private void UpdateHasChanges() => HasChanges = ComputeHasChanges();

    private DraftPackage? FindDraft(string id) => _draft.Find(id);


    // ── Package actions ────────────────────────────────────────────────────────

    // Add only records the package in the script; restore happens on the next build/run.
    // Never adds a second entry differing only by case; re-adding the same package is a no-op.
    private void AddPackage(string id, string? version)
    {
        if (!HasFrontMatter || !_draft.Add(id, version)) return;
        OnDraftPackagesChanged();
    }

    private void UpdatePackage(string id, string? version)
    {
        if (!HasFrontMatter || !_draft.Update(id, version)) return;
        OnDraftPackagesChanged();
    }

    private void RemovePackage(string id)
    {
        if (!HasFrontMatter || !_draft.Remove(id)) return;
        OnDraftPackagesChanged();
    }

    // Row buttons use the row's own version (latest from the feed, or the cached one); the details
    // column uses the version picked there.
    private void AddRowPackage(PackageListItemViewModel row) => AddPackage(row.Id, row.Version);
    private void UpdateRowPackage(PackageListItemViewModel row) => UpdatePackage(row.Id, row.Version);
    private void RemoveRowPackage(PackageListItemViewModel row) => RemovePackage(row.Id);

    private void AddSelectedPackage()
    {
        if (SelectedPackage is { } item) AddPackage(item.Id, Versions.Selected);
    }

    private void UpdateSelectedPackage()
    {
        if (SelectedPackage is { } item) UpdatePackage(item.Id, Versions.Selected);
    }

    private void RemoveSelectedPackage()
    {
        if (SelectedPackage is { } item) RemovePackage(item.Id);
    }

    private void OnDraftPackagesChanged()
    {
        Connections.OnPackagesChanged();
        Online.RefreshScriptState();
        RebuildLocal();

        SelectedScriptVersion = _detailsId is null ? null : FindDraft(_detailsId)?.Version;
        UpdateHasChanges();
    }

    // ── Local column ───────────────────────────────────────────────────────────

    // The script's packages first, then cached packages that aren't in the script.
    private void RebuildLocal()
    {
        EnsureCacheLoaded();

        var filter = LocalFilter.Trim();
        bool Matches(string id) => filter.Length == 0 || id.Contains(filter, StringComparison.OrdinalIgnoreCase);

        var items = new List<PackageListItemViewModel>();
        foreach (var p in _draft.Packages.Where(p => Matches(p.Id)))
        {
            var known = Online.FindResult(p.Id);
            items.Add(new PackageListItemViewModel(p.Id, p.Version, known?.Description ?? "",
                known?.TotalDownloads ?? 0, p.Version, HasFrontMatter));
        }
        foreach (var c in (_cachedPackages ?? []).Where(c => FindDraft(c.Id) is null && Matches(c.Id)))
        {
            var known = Online.FindResult(c.Id);
            items.Add(new PackageListItemViewModel(c.Id, c.LatestVersion, known?.Description ?? "",
                known?.TotalDownloads ?? 0, null, HasFrontMatter));
        }

        var selectedId = _selectedLocalPackage?.Id;
        _rebuildingLocal = true;
        try
        {
            LocalPackages = items;
            this.RaisePropertyChanged(nameof(LocalPackages));
            this.RaisePropertyChanged(nameof(HasLocalPackages));
        }
        finally
        {
            _rebuildingLocal = false;
        }

        // Keep the same package selected in this list when it's still there.
        _selectedLocalPackage = selectedId is null ? null : FindById(LocalPackages, selectedId);
        this.RaisePropertyChanged(nameof(SelectedLocalPackage));

        LocalMessage = LocalPackages.Count > 0
            ? null
            : filter.Length > 0
                ? "No packages in this script or the local cache match the filter."
                : _draft.Packages.Count == 0 && (_cachedPackages?.Count ?? 0) == 0 && LocalError is null
                    ? "This script has no packages and the local package cache is empty."
                    : null;
    }

    private void EnsureCacheLoaded()
    {
        if (_cacheLoadAttempted) return;
        _cacheLoadAttempted = true;
        try
        {
            _cachedPackages = _cache.GetCachedPackages() ?? [];
            LocalError = null;
        }
        catch (Exception ex)
        {
            _cachedPackages = null;
            LocalError = $"Couldn't read the local package cache: {ex.Message}";
        }
    }

    private void RetryLocal()
    {
        _cacheLoadAttempted = false;
        RebuildLocal();
    }

    private void ClearLocalSelection()
    {
        if (_selectedLocalPackage is null) return;
        _selectedLocalPackage = null;
        this.RaisePropertyChanged(nameof(SelectedLocalPackage));
    }

    private static PackageListItemViewModel? FindById(IEnumerable<PackageListItemViewModel> items, string id)
        => items.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    // ── Package sources ────────────────────────────────────────────────────────

    // Re-reads the package sources (after the configurator saved them, or on open) and searches again;
    // another source may describe a package differently, so its details are fetched again too.
    public void ReloadSources()
    {
        Online.ReloadSources();
        Metadata.ClearCache();
        if (_detailsId is not null) LoadDetails();
    }

    // ── Selection / versions ───────────────────────────────────────────────────

    private void SetSelectedPackage(PackageListItemViewModel? item)
    {
        var sameId = item is not null && _detailsId is not null
                     && string.Equals(item.Id, _detailsId, StringComparison.OrdinalIgnoreCase);

        _selectedPackage = item;
        this.RaisePropertyChanged(nameof(SelectedPackage));
        this.RaisePropertyChanged(nameof(HasSelection));
        this.RaisePropertyChanged(nameof(DetailsTitle));
        this.RaisePropertyChanged(nameof(DetailsDescription));
        this.RaisePropertyChanged(nameof(DetailsDownloads));
        this.RaisePropertyChanged(nameof(HasDetailsDownloads));

        // The same package picked in the other list or re-listed: keep its versions and choice.
        if (sameId) return;

        _detailsId = item?.Id;
        SelectedScriptVersion = item is null ? null : FindDraft(item.Id)?.Version;

        Versions.Show(_detailsId, SelectedScriptVersion);
        LoadDetails();
    }

    // Versions available without the network: the script's own value (which may be "latest" or a
    // range), the version the list row came with, and the locally cached one.
    private List<string> KnownVersions(PackageListItemViewModel? item)
    {
        if (item is null) return [];
        var cached = _cachedPackages?
            .FirstOrDefault(c => string.Equals(c.Id, item.Id, StringComparison.OrdinalIgnoreCase))?.LatestVersion;
        return new[] { FindDraft(item.Id)?.Version, item.Version, cached }
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // ── Dispose ────────────────────────────────────────────────────────────────

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Online.Dispose();
        Versions.Dispose();
        Metadata.Dispose();

        References.Dispose();
        _disposables.Dispose();
        GC.SuppressFinalize(this);
    }
}
