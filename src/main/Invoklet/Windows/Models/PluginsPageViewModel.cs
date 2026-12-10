using Invoklet.Plugins;
using Invoklet.Plugins.Hosting;
using Invoklet.Shared;
using NuGet.Versioning;
using ReactiveUI;

namespace Invoklet.Windows.Models;

public sealed record PluginStatusRow(string Name, string Id, string? Version, string Roles, string Trust, string Status,
    IReadOnlyList<string> Diagnostics)
{
    public string Metadata => string.Join(" · ", new[] { Version, Roles, Trust }.Where(value => !string.IsNullOrEmpty(value)));
    public bool IsContentVerified { get; init; }
    public bool CanToggle { get; init; }
    public bool CanRemove { get; init; }
    internal PluginInventoryEntry? RestoreFrom { get; init; }
    public bool CanRestore => RestoreFrom is not null;
    public string RestoreAutomationName => $"Restore the previous version of {Name}";
    public bool DesiredEnabled { get; init; }
    public string ToggleLabel => DesiredEnabled ? "Disable" : "Enable";
    public string ToggleAutomationName => $"{ToggleLabel} {Name}";
    /// <summary>The feed's newer version of this plugin, when it has one.</summary>
    public PluginFeedRow? Update { get; init; }
    public bool CanUpdate => Update is { CanInstall: true };
    public string UpdateTip => Update is null ? "" : $"Update to {Update.Package.LatestVersion}";
    public string UpdateAutomationName => $"Update {Name}";
    public string RemoveAutomationName => $"Remove {Name}";
}

/// <summary>A package the plugin feed offers, with what installing it would mean here.</summary>
public sealed record PluginFeedRow(PluginFeedPackage Package, string State, bool CanInstall)
{
    public string Name => Package.Title;
    public string Metadata => $"{Package.Id} · {Package.LatestVersion}";
    public PluginInventoryEntry? UpdateFrom { get; init; }
    public string ActionLabel => UpdateFrom is null ? "Install" : "Update";
    public string InstallAutomationName => $"{ActionLabel} {Package.Title}";
    /// <summary>Installed or included with Invoklet: the row is shown with the installed plugins, not as available.</summary>
    public bool IsInstalled { get; init; }
}

/// <param name="startupError">What kept the host from applying its plugin arguments at this start, if anything; shown first.</param>
public sealed class PluginsPageViewModel(PluginSession session, Func<PluginInventory> readInventory, Func<Task> restart,
    string? startupError = null, Func<string, bool>? directoryExists = null, Action<string, bool>? setEnabled = null,
    Func<PluginPackageInstaller>? createInstaller = null, Func<PluginFeedResolver>? createFeed = null) : ViewModelBase, IDisposable
{
    private IReadOnlyList<PluginFeedRow> _feedPackages = [];
    private string? _feedStatus;
    private bool _isFeedBusy;
    private bool _changingState;
    private bool _disposed;
    private int _refreshGeneration;
    private readonly CancellationTokenSource _lifetime = new();

    private IReadOnlyList<PluginStatusRow> _rows = [];
    private IReadOnlyList<string> _diagnostics = [];
    private bool _hasPendingRestart;
    private string? _writeError;
    private string _searchText = "";
    private IReadOnlyList<PluginStatusRow> _visibleRows = [];
    private IReadOnlyList<PluginFeedRow> _availablePackages = [];

    public IReadOnlyList<PluginStatusRow> Rows => _rows;
    public IReadOnlyList<string> Diagnostics => _diagnostics;
    public bool HasPendingRestart => _hasPendingRestart;
    public bool IsEmpty => Rows.Count == 0 && Diagnostics.Count == 0;
    public bool CanInstall => createInstaller is not null;
    public bool CanBrowse => createFeed is not null && createInstaller is not null;
    public IReadOnlyList<PluginFeedRow> FeedPackages => _feedPackages;
    public string? FeedStatus => _feedStatus;
    public bool IsFeedBusy => _isFeedBusy;

    /// <summary>Filters both lists by name, id or description.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == (value ?? "")) return;
            this.RaiseAndSetIfChanged(ref _searchText, value ?? "");
            ShowLists();
        }
    }

    /// <summary>The installed plugins that match <see cref="SearchText"/>.</summary>
    public IReadOnlyList<PluginStatusRow> VisibleRows => _visibleRows;

    /// <summary>The feed's plugins that are not installed and match <see cref="SearchText"/>; shown after the installed ones.</summary>
    public IReadOnlyList<PluginFeedRow> AvailablePackages => _availablePackages;
    public bool HasAvailablePackages => _availablePackages.Count > 0;

    /// <summary>Reads the installed plugins again, then checks the feed for new plugins and updates.</summary>
    public async Task ReloadAsync()
    {
        await RefreshAsync();
        await BrowseAsync();
    }

    /// <summary>Lists the feed's plugin packages; nothing is downloaded until one is installed.</summary>
    internal async Task BrowseAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || !CanBrowse || IsFeedBusy || _changingState) return;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        cancellationToken = lifetime.Token;
        SetFeed(busy: true, "Checking the plugin feed…");
        try
        {
            var packages = await Task.Run(() => createFeed!().ListAsync(cancellationToken), cancellationToken);
            var inventory = await Task.Run(readInventory, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ShowFeedRows(packages, inventory);
            SetFeed(busy: false, packages.Count == 0 ? "The plugin feed lists no plugins." : null);
        }
        catch (PluginFeedException ex)
        {
            SetFeed(busy: false, ex.Message);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            SetFeed(busy: false, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            SetFeed(busy: false, PackageError);
        }
    }

    /// <summary>
    /// Downloads compatible packages and asks for approval of every new dependency before installing any of them. An update also
    /// brings its installed dependencies to their newest compatible feed version, all in one approval and one inventory change.
    /// </summary>
    /// <param name="confirm">Asks to approve a package from its manifest, its file and the version it updates, if any.</param>
    internal async Task InstallFromFeedAsync(PluginFeedRow row, Func<PluginManifest, string, string?, Task<bool>> confirm,
        CancellationToken cancellationToken = default)
    {
        if (_disposed || !CanBrowse || IsFeedBusy || _changingState || !row.CanInstall) return;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        cancellationToken = lifetime.Token;
        SetFeed(busy: true, $"{(row.UpdateFrom is null ? "Installing" : "Updating")} {row.Name}…");
        string? staging = null;
        var prepared = new List<PreparedPluginPackage>();
        string? status = null;
        try
        {
            PluginPackageInstaller? installer = null;
            var feed = await Task.Run(createFeed!, cancellationToken);
            var inventory = await Task.Run(readInventory, cancellationToken);
            var pending = session.GetPendingRestart(inventory);

            var visiting = new HashSet<string>(StringComparer.Ordinal);
            var ready = new HashSet<string>(StringComparer.Ordinal);
            var installOrder = new List<(PreparedPluginPackage Package, string Path)>();
            var replacing = new Dictionary<string, PluginInventoryEntry>(StringComparer.Ordinal);
            status = await PrepareAsync(row.Package.Id, row.Name, row.UpdateFrom?.Id, row.UpdateFrom);
            if (status is not null) return;

            var packages = installOrder.Select(item => item.Package).ToArray();
            await Task.Run(() => installer!.CheckFeedInstallation(packages, session, replacing.Values), cancellationToken);
            foreach (var (package, path) in installOrder)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!await confirm(package.Manifest, path, replacing.GetValueOrDefault(package.Manifest.Id)?.Version)) return;
            }
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Run(() => installer!.InstallFromFeed(packages, session, replacing.Values), cancellationToken);
            await PackageChangedAsync(null);

            async Task<string?> PrepareAsync(string id, string name, string? pluginId, PluginInventoryEntry? updating = null,
                bool optional = false)
            {
                if (ready.Contains(id)) return null;
                if (!visiting.Add(id)) return $"Plugin '{id}' has a circular dependency.";
                if (prepared.Count >= 16) return "This installation requires more than 16 plugin packages.";
                var skipped = new List<string>();
                Func<string, bool>? acceptVersion = updating is null ? null : version => IsNewerVersion(version, updating.Version);
                var choice = await Task.Run(() => feed.ChooseAsync(id, skipped, cancellationToken, acceptVersion, pluginId), cancellationToken);
                if (choice is null && optional)
                {
                    visiting.Remove(id);
                    ready.Add(id);
                    return null;
                }
                if (choice is null)
                    return updating is null ? $"No version of {name} works with this Invoklet. Newest: {skipped[0]}"
                        : $"No newer version of {name} works with this Invoklet. {skipped[0]}";
                if (updating is not null) replacing[updating.Id] = updating;

                staging ??= await Task.Run(() => Directory.CreateTempSubdirectory("invoklet-plugin-").FullName, cancellationToken);
                var path = Path.Combine(staging, $"{choice.Id}.{choice.Version}.nupkg");
                await File.WriteAllBytesAsync(path, choice.Package, cancellationToken);
                installer ??= await Task.Run(createInstaller!, cancellationToken);
                var package = await Task.Run(() => installer.PrepareArchive(path), cancellationToken);
                prepared.Add(package);
                foreach (var dependency in package.Manifest.DependsOn)
                {
                    // The feed may publish the plugin under a prefixed package id; the listing says which.
                    var dependencyPackage = PluginFeedResolver.Find(_feedPackages.Select(item => item.Package), dependency);
                    if (DependencyAvailable(inventory, pending, dependency))
                    {
                        // Bundled and manually installed dependencies stay as they are; one with no newer version is skipped.
                        if (row.UpdateFrom is not null && dependencyPackage is not null
                            && inventory.Entries.FirstOrDefault(entry => entry.Id == dependency) is { } installed
                            && PluginPackageInstaller.IsManaged(installed)
                            && await PrepareAsync(dependencyPackage.Id, dependencyPackage.Title, dependency, installed, optional: true) is { } updateError)
                            return updateError;
                        continue;
                    }
                    if (inventory.Entries.Any(entry => entry.Id == dependency) || session.Rejected.Any(plugin => plugin.Id == dependency))
                        return $"Enable or repair required plugin '{dependency}' in Preferences → Plugins first.";
                    if (await PrepareAsync(dependencyPackage?.Id ?? dependency, dependencyPackage?.Title ?? dependency, dependency) is { } error)
                        return error;
                }
                installOrder.Add((package, path));
                visiting.Remove(id);
                ready.Add(id);
                return null;
            }
        }
        catch (PluginFeedException ex)
        {
            status = ex.Message;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (PluginRegistrationException ex)
        {
            status = ex.Message;
            await PackageChangedAsync(status);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            status = PackageError;
            await PackageChangedAsync(status);
        }
        finally
        {
            await Task.Run(() =>
            {
                foreach (var package in prepared)
                {
                    try { package.Dispose(); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                if (staging is not null)
                {
                    try { Directory.Delete(staging, recursive: true); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
            });
            SetFeed(busy: false, status);
        }
    }

    private bool DependencyAvailable(PluginInventory inventory, IReadOnlyList<string> pending, string id) =>
        inventory.Entries.FirstOrDefault(entry => entry.Id == id) is { } dependency
            ? dependency.Enabled && dependency.Approved
                && (!session.Rejected.Any(plugin => plugin.Id == id) || pending.Contains(id))
            : session.Find(id) is { Trust: PluginTrust.Bundled or PluginTrust.Development };

    private PluginFeedRow FeedRow(PluginFeedPackage package, PluginInventory inventory)
    {
        if (Rows.Any(row => PluginFeedResolver.Names(package.Id, row.Id) && row.Trust == nameof(PluginTrust.Bundled)))
            return new PluginFeedRow(package, "Included with Invoklet", CanInstall: false) { IsInstalled = true };
        var entry = inventory.Entries.Where(item => PluginFeedResolver.Names(package.Id, item.Id)).MaxBy(item => item.Id.Length);
        if (PluginPackageInstaller.IsManaged(entry) && IsNewerVersion(package.LatestVersion, entry.Version))
            return new PluginFeedRow(package, $"Installed {entry.Version}; {package.LatestVersion} is available.", CanInstall: CanInstall)
            {
                UpdateFrom = entry,
                IsInstalled = true,
            };
        if (entry is { Source: not PluginInventoryStore.BundledSource })
            return new PluginFeedRow(package, $"Installed {entry.Version}", CanInstall: false) { IsInstalled = true };
        return new PluginFeedRow(package, "", CanInstall: CanInstall);
    }

    private static bool IsNewerVersion(string candidate, string installed) =>
        NuGetVersion.TryParse(candidate, out var candidateVersion) && NuGetVersion.TryParse(installed, out var installedVersion)
        && VersionComparer.VersionRelease.Compare(candidateVersion, installedVersion) > 0;

    private void ShowFeedRows(IEnumerable<PluginFeedPackage> packages, PluginInventory inventory)
    {
        this.RaiseAndSetIfChanged(ref _feedPackages, packages.Select(package => FeedRow(package, inventory)).ToArray(), nameof(FeedPackages));
        // Each update is offered on the first row of the plugin it updates.
        var updates = _feedPackages.Where(row => row.UpdateFrom is not null).ToList();
        var rows = _rows.Select(row =>
        {
            var update = updates.Find(item => item.UpdateFrom!.Id == row.Id);
            if (update is not null) updates.Remove(update);
            return row.Update == update ? row : row with { Update = update };
        }).ToArray();
        if (!rows.SequenceEqual(_rows)) this.RaiseAndSetIfChanged(ref _rows, rows, nameof(Rows));
        ShowLists();
    }

    private void ShowLists()
    {
        var query = _searchText.Trim();
        bool Matches(params string?[] values) =>
            query.Length == 0 || values.Any(value => value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true);
        this.RaiseAndSetIfChanged(ref _visibleRows, _rows.Where(row => Matches(row.Name, row.Id, row.Metadata)).ToArray(), nameof(VisibleRows));
        this.RaiseAndSetIfChanged(ref _availablePackages, _feedPackages
            .Where(row => !row.IsInstalled && Matches(row.Name, row.Package.Id, row.Package.Description)).ToArray(), nameof(AvailablePackages));
        this.RaisePropertyChanged(nameof(HasAvailablePackages));
    }

    private void SetFeed(bool busy, string? status)
    {
        if (_disposed) return;
        this.RaiseAndSetIfChanged(ref _isFeedBusy, busy, nameof(IsFeedBusy));
        this.RaiseAndSetIfChanged(ref _feedStatus, status, nameof(FeedStatus));
    }

    /// <summary>Reviews a NuGet plugin package, asks <paramref name="confirm"/> to approve it and installs it for the next start.</summary>
    internal async Task InstallAsync(string path, Func<PluginManifest, Task<bool>> confirm)
    {
        if (_disposed || createInstaller is null) return;
        var token = _lifetime.Token;
        PreparedPluginPackage? package = null;
        try
        {
            var installer = await Task.Run(createInstaller, token);
            package = await Task.Run(() => installer.PrepareArchive(path), token);
            var inventory = await Task.Run(readInventory, token);
            var pending = session.GetPendingRestart(inventory);
            var unavailableDependencies = package.Manifest.DependsOn.Where(id => !DependencyAvailable(inventory, pending, id)).ToArray();
            if (unavailableDependencies.Length > 0)
            {
                var message = $"Install or enable these required plugins in Preferences → Plugins first: {string.Join(", ", unavailableDependencies)}.";
                await PackageChangedAsync(message);
                SetFeed(busy: false, message);
                return;
            }
            if (token.IsCancellationRequested || !await confirm(package.Manifest)) return;
            await Task.Run(() => installer.Install(package), token);
            await PackageChangedAsync(null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or ArgumentException)
        {
            await PackageChangedAsync(PackageError);
        }
        finally
        {
            if (package is not null) await Task.Run(package.Dispose);
        }
    }

    internal async Task RemoveAsync(PluginStatusRow row, Func<Task<bool>> confirm)
    {
        if (_disposed || createInstaller is null || !row.CanRemove || !Rows.Contains(row)) return;
        var token = _lifetime.Token;
        try
        {
            if (!await confirm()) return;
            await Task.Run(() => createInstaller().Remove(row.Id), token);
            await PackageChangedAsync(null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (PluginRegistrationException ex)
        {
            await PackageChangedAsync(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            await PackageChangedAsync(PackageError);
        }
    }

    internal async Task RestorePreviousAsync(PluginStatusRow row, Func<Task<bool>> confirm)
    {
        if (_disposed || createInstaller is null || row.RestoreFrom is not { } installed || !Rows.Contains(row)) return;
        var token = _lifetime.Token;
        try
        {
            if (!await confirm()) return;
            await Task.Run(() => createInstaller().RestorePrevious(installed, session), token);
            await PackageChangedAsync(null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (PluginRegistrationException ex)
        {
            await PackageChangedAsync(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            await PackageChangedAsync(PackageError);
        }
    }

    internal Task ReportPackageErrorAsync() => PackageChangedAsync(PackageError);

    private const string PackageError = "Could not update the plugin package. Check its manifest, ID and version, then try again.";

    private Task PackageChangedAsync(string? error)
    {
        _writeError = error;
        return RefreshAsync();
    }

    public async Task ToggleAsync(PluginStatusRow row)
    {
        if (_disposed || _changingState || IsFeedBusy || setEnabled is null || !Rows.Contains(row) || !row.CanToggle) return;
        _changingState = true;
        var token = _lifetime.Token;
        try
        {
            await Task.Run(() => setEnabled(row.Id, !row.DesiredEnabled), token);
            _writeError = null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (PluginRegistrationException ex)
        {
            _writeError = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _writeError = "Could not change the plugin state. Refresh and try again.";
        }
        finally
        {
            try { await RefreshAsync(); }
            finally { _changingState = false; }
        }
    }

    public async Task RefreshAsync()
    {
        if (_disposed) return;
        var token = _lifetime.Token;
        var generation = ++_refreshGeneration;
        try
        {
            var (inventory, entries, missing) = await Task.Run(() =>
            {
                var current = readInventory();
                var entries = current.Entries.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
                HashSet<string> missing = directoryExists is null ? [] : session.Loaded
                    .Where(plugin => plugin.Trust == PluginTrust.Trusted
                        && entries.GetValueOrDefault(plugin.Id)?.Version == plugin.Manifest.Version && !directoryExists(plugin.Directory))
                    .Select(plugin => plugin.Id).ToHashSet(StringComparer.Ordinal);
                return (current, entries, missing);
            }, token);
            if (_disposed || generation != _refreshGeneration) return;
            ApplyInventory(inventory, entries, missing);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            if (_disposed || generation != _refreshGeneration) return;
            this.RaiseAndSetIfChanged(ref _diagnostics, ["The user plugin inventory could not be read."], nameof(Diagnostics));
            this.RaisePropertyChanged(nameof(IsEmpty));
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private void ApplyInventory(PluginInventory inventory, IReadOnlyDictionary<string, PluginInventoryEntry> entries, HashSet<string> missing)
    {
        var rows = session.Loaded.Select(plugin => CurrentRow(plugin.Id, plugin.Manifest, plugin.Trust, "Loaded", plugin.Diagnostics))
            .Concat(session.Rejected.Select(plugin => CurrentRow(plugin.Id, plugin.Manifest, plugin.Trust,
                RejectedStatus(plugin.Diagnostics), plugin.Diagnostics)))
            .ToList();
        var rowDiagnostics = session.Loaded.SelectMany(plugin => plugin.Diagnostics)
            .Concat(session.Rejected.SelectMany(plugin => plugin.Diagnostics)).ToHashSet();
        var diagnostics = session.Diagnostics.Where(diagnostic => !rowDiagnostics.Contains(diagnostic))
            .Select(diagnostic => diagnostic.Message).Distinct(StringComparer.Ordinal).ToList();
        if (!string.IsNullOrWhiteSpace(startupError)) diagnostics.Insert(0, startupError);
        if (_writeError is not null) diagnostics.Insert(0, _writeError);

        IReadOnlyList<string> pending;
        try { pending = session.GetPendingRestart(inventory); }
        catch (InvalidOperationException)
        {
            pending = [];
            const string unreadable = "The user plugin inventory could not be read.";
            if (!diagnostics.Contains(unreadable, StringComparer.Ordinal)) diagnostics.Add(unreadable);
        }

        var unreadableInventory = diagnostics.Contains("The user plugin inventory could not be read.", StringComparer.Ordinal);
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var entry = entries.GetValueOrDefault(row.Id);
            var bundled = row.Trust == nameof(PluginTrust.Bundled);
            var installed = row.Trust == nameof(PluginTrust.Trusted) && entry is { Approved: true }
                && entry.Source != PluginInventoryStore.BundledSource && entry.Version == row.Version;
            var manageable = installed || bundled && (row.Status is "Loaded" or "Disabled");
            var canRemove = CanInstall && !unreadableInventory && installed && PluginPackageInstaller.IsManaged(entry);
            rows[index] = row with
            {
                CanToggle = setEnabled is not null && !unreadableInventory && manageable,
                CanRemove = canRemove,
                RestoreFrom = installed ? Restorable(entry) : null,
                // Approval covers the exact package bytes, so changed contents are approved again by reinstalling the package.
                Diagnostics = canRemove && row.Status == ContentChanged
                    ? [.. row.Diagnostics, "Remove the plugin and install its package again to approve the new contents."]
                    : row.Diagnostics,
                DesiredEnabled = bundled ? entry is not { Source: PluginInventoryStore.BundledSource, Enabled: false } : entry?.Enabled == true,
            };
        }
        foreach (var id in pending.Union(missing, StringComparer.Ordinal))
        {
            var current = rows.Find(row => row.Id == id && row.Trust == nameof(PluginTrust.Bundled))
                ?? rows.Find(row => row.Id == id && row.Trust == nameof(PluginTrust.Trusted));
            var desired = entries.GetValueOrDefault(id);
            rows.Add(new PluginStatusRow(current?.Name ?? id, id, desired?.Version ?? current?.Version,
                current?.Roles ?? (desired is null ? "" : string.Join(", ", desired.Roles)), current?.Trust ?? nameof(PluginTrust.Trusted), "Pending restart",
                current?.Trust == nameof(PluginTrust.Bundled) ? [desired is null ? "Will be enabled." : "Will be disabled."]
                    : desired is null ? ["Removed from the plugin inventory."] : missing.Contains(id) ? ["The plugin folder is missing."]
                    : current?.Version is { } version && version != desired.Version
                        ? [DescribeVersionChange(version, desired)]
                        : [desired.Enabled ? "Will be enabled." : "Will be disabled."])
            {
                CanToggle = setEnabled is not null && !unreadableInventory && current?.Trust != nameof(PluginTrust.Bundled)
                    && desired is { Approved: true, Source: not PluginInventoryStore.BundledSource }
                    && !rows.Any(row => row.Id == id && row.CanToggle),
                DesiredEnabled = desired?.Enabled == true,
                CanRemove = CanInstall && !unreadableInventory && current is null
                    && PluginPackageInstaller.IsManaged(desired),
                RestoreFrom = current?.Version != desired?.Version ? Restorable(desired) : null,
            });
        }

        foreach (var entry in inventory.Entries)
        {
            if (Restorable(entry) is null || rows.Any(row => row.Id == entry.Id && row.Version == entry.Version
                    && row.Trust == nameof(PluginTrust.Trusted))) continue;
            rows.Add(new PluginStatusRow(entry.Id, entry.Id, entry.Version, string.Join(", ", entry.Roles),
                nameof(PluginTrust.Trusted), "Unavailable", ["The selected plugin version could not be loaded."])
            {
                RestoreFrom = entry,
            });
        }

        this.RaiseAndSetIfChanged(ref _rows, rows.AsReadOnly(), nameof(Rows));
        this.RaiseAndSetIfChanged(ref _diagnostics, diagnostics.AsReadOnly(), nameof(Diagnostics));
        this.RaiseAndSetIfChanged(ref _hasPendingRestart, pending.Count > 0 || missing.Count > 0, nameof(HasPendingRestart));
        this.RaisePropertyChanged(nameof(IsEmpty));
        ShowFeedRows(_feedPackages.Select(item => item.Package), inventory);

        PluginInventoryEntry? Restorable(PluginInventoryEntry? entry) =>
            CanInstall && !unreadableInventory && entry?.PreviousApproval is not null ? entry : null;
    }

    private static string DescribeVersionChange(string current, PluginInventoryEntry desired)
    {
        var change = IsNewerVersion(desired.Version, current)
            ? $"Will update from {current} to {desired.Version}."
            : $"Will restore version {desired.Version}.";
        return desired.Enabled ? change : change + " The plugin will remain disabled.";
    }

    public Task RestartAsync() => HasPendingRestart ? restart() : Task.CompletedTask;

    private static string RejectedStatus(IReadOnlyList<PluginDiagnostic> diagnostics) =>
        diagnostics.Any(item => item.Code == PluginDiagnosticCode.PluginDisabled) ? "Disabled"
        : diagnostics.Any(item => item.Code == PluginDiagnosticCode.PluginContentChanged) ? ContentChanged
        : "Rejected";

    private const string ContentChanged = "Content changed";

    private static PluginStatusRow CurrentRow(string id, PluginManifest? manifest, PluginTrust trust, string status,
        IReadOnlyList<PluginDiagnostic> diagnostics)
    {
        var messages = diagnostics.Select(diagnostic => diagnostic.Message).Distinct(StringComparer.Ordinal);
        return new(manifest?.DisplayName ?? id, id, manifest?.Version,
            manifest is null ? "" : string.Join(", ", manifest.Roles.Keys.Select(PluginRoles.Name).Order(StringComparer.Ordinal)),
            trust.ToString(), status, messages.ToArray())
        { IsContentVerified = status == "Loaded" && trust is PluginTrust.Bundled or PluginTrust.Trusted };
    }
}
