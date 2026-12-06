using System.Reactive;
using Invoklet.Contracts;
using Invoklet.Services;
using ReactiveUI;

namespace Invoklet.Windows.Models;

// One line of a package's dependency list: a target framework (header) or a package below it.
public sealed record PackageDetailLine(string Text, bool IsHeader);

// The part of the package card the sources describe: dependencies, license and project page of the selected package
// at the selected version. Loaded off the UI thread; an answer for a package or version no longer selected is
// dropped, and each part shows only when a source supplies it. Adding the package never waits for it.
public sealed class PackageMetadataViewModel : ReactiveObject, IDisposable
{
    private readonly IPackageSearchService _search;
    private readonly LatestRequest _request = new();
    // What the sources said about a package version, so going back to one needs no new request;
    // null is also an answer (no source supplies it). Dropped when the sources change.
    private readonly Dictionary<string, PackageDetails?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private PackageDetails? _details;
    private bool _disposed;

    public PackageMetadataViewModel(IPackageSearchService search)
    {
        _search = search;
        OpenLinkCommand = ReactiveCommand.CreateFromTask<string>(OpenLinkAsync);
    }

    // Opens a web address of the card in the browser; set by the window. Only http(s) addresses the
    // card itself showed are opened.
    internal Func<Uri, Task>? LinkLauncher { get; set; }

    // Awaited by tests; the UI never needs it.
    internal Task Pending { get; private set; } = Task.CompletedTask;

    public bool IsLoading
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string? Error
    {
        get;
        private set { this.RaiseAndSetIfChanged(ref field, value); this.RaisePropertyChanged(nameof(HasError)); }
    }

    public bool HasError => Error is not null;

    // What the sources supplied for the selected package version; null while loading or when they supply nothing.
    private PackageDetails? Details
    {
        get => _details;
        set
        {
            _details = value;
            this.RaisePropertyChanged(nameof(License));
            this.RaisePropertyChanged(nameof(HasLicense));
            this.RaisePropertyChanged(nameof(LicenseUrl));
            this.RaisePropertyChanged(nameof(HasLicenseLink));
            this.RaisePropertyChanged(nameof(ProjectUrl));
            this.RaisePropertyChanged(nameof(HasProjectUrl));
            this.RaisePropertyChanged(nameof(Dependencies));
            this.RaisePropertyChanged(nameof(HasDependencies));
            this.RaisePropertyChanged(nameof(HasNoDependencies));
        }
    }

    // A license given only as an address is shown as that address.
    public string? License => Details is { } d ? d.License ?? d.LicenseUrl : null;
    public bool HasLicense => License is not null;
    public string? LicenseUrl => Details?.LicenseUrl;
    public bool HasLicenseLink => LicenseUrl is not null;
    public string? ProjectUrl => Details?.ProjectUrl;
    public bool HasProjectUrl => ProjectUrl is not null;

    // One line per framework and one per dependency below it.
    public IReadOnlyList<PackageDetailLine> Dependencies => Details is null ? [] :
    [
        .. Details.DependencyGroups.SelectMany(g => g.Dependencies
            .Select(d => new PackageDetailLine(d.VersionRange.Length == 0 ? d.Id : $"{d.Id} ({d.VersionRange})", false))
            .Prepend(new PackageDetailLine(g.TargetFramework, true))),
    ];

    public bool HasDependencies => Dependencies.Count > 0;

    // Said only when a source did describe the package: otherwise nothing is known.
    public bool HasNoDependencies => Details is { DependencyGroups.Count: 0 };

    public ReactiveCommand<string, Unit> OpenLinkCommand { get; }

    /// <summary>Shows what the sources say about a package version; null <paramref name="id"/>: no package is selected.</summary>
    internal void Load(string? id, string? version)
    {
        var generation = _request.Invalidate();

        Error = null;
        if (id is null)
        {
            IsLoading = false;
            Details = null;
            Pending = Task.CompletedTask;
            return;
        }

        if (_cache.TryGetValue(Key(id, version), out var cached))
        {
            IsLoading = false;
            Details = cached;
            Pending = Task.CompletedTask;
            return;
        }

        Details = null;
        Pending = LoadAsync(id, version, generation, _request.NewToken());
    }

    /// <summary>Forgets what the sources said: another source may describe a package differently.</summary>
    internal void ClearCache() => _cache.Clear();

    private bool IsCurrent(int generation) => !_disposed && _request.IsCurrent(generation);

    private static string Key(string id, string? version) => id + "|" + (version ?? "");

    private async Task LoadAsync(string id, string? version, int generation, CancellationToken ct)
    {
        IsLoading = true;
        PackageDetails? details;
        try
        {
            details = await Task.Run(() => _search.GetDetailsAsync(id, version, ct), CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            // The card still works without it; adding the package never waits for this.
            if (!IsCurrent(generation)) return;
            Error = $"Couldn't load the package details: {ex.Message}";
            IsLoading = false;
            return;
        }

        if (!IsCurrent(generation)) return;
        _cache[Key(id, version)] = details;
        Details = details;
        IsLoading = false;
    }

    private async Task OpenLinkAsync(string address)
    {
        var allowed = address == LicenseUrl || address == ProjectUrl;
        if (!allowed || LinkLauncher is not { } launcher || !Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
            return;
        try
        {
            await launcher(uri);
        }
        catch (Exception ex)
        {
            Error = $"Couldn't open the link: {ex.Message}";
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _request.Dispose();
        OpenLinkCommand.Dispose();
    }
}
