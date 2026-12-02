using System.IO.Compression;

namespace Invoklet.Plugins.Hosting;

/// <summary>Prepares a copy for review before it can enter the user's plugin inventory.</summary>
public sealed class PluginPackageInstaller(string userDirectory, PluginInventoryStore inventory, BundledPluginCatalog bundled,
    Version applicationVersion)
{
    public const string InstalledSource = "preferences";
    // A connector carries native assets for every supported runtime; SQL Server's identity broker alone is tens of megabytes.
    private const long MaxArchiveBytes = 256L * 1024 * 1024;

    /// <summary>Extracts a NuGet package and prepares its <c>plugin/</c> folder for review.</summary>
    public PreparedPluginPackage PrepareArchive(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".nupkg", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose a NuGet package (.nupkg).");
        using var archive = ZipFile.OpenRead(path);
        if (archive.Entries.Count > 2048 || archive.Entries.Sum(entry => (decimal)entry.Length) > MaxArchiveBytes
            || archive.Entries.Any(entry => ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000))
            throw new InvalidDataException("The archive exceeds the plugin package limits or contains a link.");
        var staging = CreateStaging();
        try
        {
            ExtractArchive(archive, staging);
            var payload = Path.Combine(staging, "plugin");
            if (!Directory.Exists(payload))
                throw new InvalidDataException("The NuGet package has no plugin folder.");
            return Prepare(payload);
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }
    }

    private static void ExtractArchive(ZipArchive archive, string staging)
    {
        var remaining = MaxArchiveBytes;
        var buffer = new byte[81920];
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            var directory = name.EndsWith('/');
            var relative = directory ? name[..^1] : name;
            if (relative.Split('/').Any(part => part.Length == 0 || part.Contains(':') || part.EndsWith('.') || part.EndsWith(' ')))
                throw new IOException("The archive contains an invalid plugin path.");
            var destination = Path.GetFullPath(Path.Combine(staging, relative));
            if (!PluginFiles.IsInside(staging, destination))
                throw new IOException("The archive entry is outside the plugin package.");
            if (directory)
            {
                if (entry.Length != 0) throw new InvalidDataException("An archive directory contains data.");
                Directory.CreateDirectory(destination);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var input = entry.Open();
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            long written = 0;
            int count;
            while ((count = input.Read(buffer)) != 0)
            {
                remaining -= count;
                written += count;
                if (remaining < 0 || written > entry.Length)
                    throw new InvalidDataException("The archive exceeds its declared size or the plugin package limit.");
                output.Write(buffer, 0, count);
            }
            if (written != entry.Length) throw new InvalidDataException("An archive entry has an incorrect size.");
        }
    }

    private PreparedPluginPackage Prepare(string source)
    {
        // Hashing also rejects links throughout the source tree.
        var sourceHash = PluginContent.ComputeHash(source);
        var staging = CreateStaging();
        try
        {
            CopyDirectory(source, staging);
            if (PluginContent.ComputeHash(staging) != sourceHash)
                throw new IOException("The package changed while it was being copied.");
            return ReadPreparedPackage(staging, sourceHash);
        }
        catch
        {
            Directory.Delete(staging, recursive: true);
            throw;
        }
    }

    private PreparedPluginPackage ReadPreparedPackage(string staging, string hash)
    {
        var manifest = PluginDiscovery.ReadFolder(staging, new PluginSource(staging, PluginTrust.Trusted)).Manifest;
        if (manifest is null || bundled.ReadError is not null || bundled.Find(manifest.Id) is not null)
            throw new InvalidOperationException("Choose a valid plugin package with a unique ID.");
        // A library is code that connectors share, such as the EF Core reader of the database connectors; it registers nothing.
        if (manifest.Roles.Count != 1 || !(manifest.HasRole(PluginRole.Theme) || manifest.HasRole(PluginRole.Connection)
            || manifest.HasRole(PluginRole.Library)))
            throw new InvalidOperationException("Choose a theme, connector or library package.");
        if (manifest.HasRole(PluginRole.Theme) && manifest.Entry is not null)
            throw new InvalidOperationException("A theme package cannot contain an entry point.");
        if (!manifest.HasRole(PluginRole.Theme) && (manifest.Entry is not { } entry
            || !File.Exists(Path.Combine(staging, entry.Assembly))))
            throw new InvalidOperationException("The plugin entry assembly is missing.");
        return new PreparedPluginPackage(manifest, staging, hash);
    }

    public void Install(PreparedPluginPackage package) => Install([package], null, []);

    /// <summary>Checks the proposed feed installation before asking the user to approve it.</summary>
    /// <param name="replacing">The installed entries the packages update, as the user saw them.</param>
    public void CheckFeedInstallation(IReadOnlyList<PreparedPluginPackage> packages, PluginSession session,
        IReadOnlyCollection<PluginInventoryEntry> replacing) =>
        SelectPackages(inventory.Read(), packages, session, replacing);

    /// <summary>Selects all approved feed packages together for the next start.</summary>
    /// <param name="replacing">The installed entries the packages update, as the user saw them.</param>
    public void InstallFromFeed(IReadOnlyList<PreparedPluginPackage> packages, PluginSession session,
        IReadOnlyCollection<PluginInventoryEntry> replacing) =>
        Install(packages, session, replacing);

    private void Install(IReadOnlyList<PreparedPluginPackage> packages, PluginSession? session,
        IReadOnlyCollection<PluginInventoryEntry> replacing)
    {
        var moved = new List<(string From, string To)>();
        var dropped = new List<(string Id, string Version)>();
        inventory.Update(current =>
        {
            var selection = SelectPackages(current, packages, session, replacing);
            foreach (var package in packages)
                StagePackage(package, moved);
            dropped.AddRange(packages.SelectMany(package => DroppedVersions(current.Find(package.Manifest.Id), selection[package.Manifest.Id])));
            return selection.Values;
        }, () =>
        {
            for (var index = moved.Count - 1; index >= 0; index--)
            {
                var (from, to) = moved[index];
                Directory.Move(to, from);
            }
        });
        DeleteVersions(dropped);
    }

    private Dictionary<string, PluginInventoryEntry> SelectPackages(PluginInventory current,
        IReadOnlyList<PreparedPluginPackage> packages, PluginSession? session, IReadOnlyCollection<PluginInventoryEntry> replacing)
    {
        if (current.ReadError is not null) throw new InvalidOperationException("The plugin inventory could not be read.");
        var selection = current.Entries.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        var prepared = packages.ToDictionary(package => package.Manifest.Id, package => package.Manifest, StringComparer.Ordinal);
        var replaced = replacing.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
        if (replaced.Keys.Any(id => !prepared.ContainsKey(id)))
            throw new InvalidOperationException("The update does not contain the selected plugin.");

        foreach (var package in packages)
        {
            var manifest = package.Manifest;
            if (bundled.ReadError is not null || bundled.Find(manifest.Id) is not null)
                throw new InvalidOperationException("This ID is reserved for a bundled plugin.");
            var installed = current.Find(manifest.Id);
            var roles = manifest.Roles.Keys.Select(PluginRoles.Name).ToArray();
            var retained = installed?.RetainedVersions;
            var previousApproval = installed?.PreviousApproval;
            var enabled = true;

            if (replaced.TryGetValue(manifest.Id, out var replacingEntry))
            {
                if (!IsManaged(installed) || !SameVersion(installed.Version, replacingEntry.Version)
                    || installed.ContentHash != replacingEntry.ContentHash)
                    throw new PluginRegistrationException("The installed plugin changed. Check the feed again before updating.");
                if (!roles.SequenceEqual(installed.Roles) || SameVersion(installed.Version, manifest.Version))
                    throw new PluginRegistrationException("The new package must have a different version and the same plugin role.");
                if (previousApproval is null || session?.LoadedWithApproval(installed) == true)
                    previousApproval = new PluginVersionApproval(installed.Version, installed.ContentHash);
                else if (SameVersion(previousApproval.Version, manifest.Version))
                    previousApproval = null;
                retained = RetainReplacedVersion(installed, manifest.Version, previousApproval, session);
                enabled = installed.Enabled;
            }
            else if (installed is { Source: not PluginInventoryStore.BundledSource })
            {
                if (installed.Source != InstalledSource || !SameVersion(installed.Version, manifest.Version))
                    throw new InvalidOperationException("Remove the existing plugin version before installing another.");
                if (session is not null)
                {
                    if (!IsManaged(installed) || installed.ContentHash != package.ContentHash)
                        throw new PluginRegistrationException("The installed plugin changed. Check the feed again before installing.");
                    enabled = installed.Enabled;
                }
            }

            selection[manifest.Id] = new PluginInventoryEntry(manifest.Id, manifest.Version, roles, InstalledSource,
                manifest.Publisher, package.ContentHash, "none", enabled, Approved: true)
            {
                RetainedVersions = retained,
                PreviousApproval = previousApproval,
            };
        }

        if (session is not null)
            CheckDependencies(selection, prepared, session);
        return selection;
    }

    private void CheckDependencies(IReadOnlyDictionary<string, PluginInventoryEntry> selection,
        IReadOnlyDictionary<string, PluginManifest> prepared, PluginSession session)
    {
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var checkedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var manifest in prepared.Values)
            Visit(manifest);

        void Visit(PluginManifest manifest)
        {
            if (checkedIds.Contains(manifest.Id)) return;
            if (!visiting.Add(manifest.Id))
                throw new PluginRegistrationException($"Plugin '{manifest.Id}' has a circular dependency.");
            if (PluginFeedResolver.CheckCompatibility(manifest, applicationVersion, requireInstallableRole: false) is { } reason)
                throw new PluginRegistrationException($"'{manifest.Id}' version {manifest.Version} is incompatible: it {reason}");

            foreach (var id in manifest.DependsOn)
            {
                if (checkedIds.Contains(id) && (!selection.TryGetValue(id, out var entry) || entry.Enabled)) continue;
                if (FindDependency(id) is not { } required)
                    throw new PluginRegistrationException($"Enable or repair required plugin '{id}' in Preferences → Plugins first.");
                Visit(required);
            }

            visiting.Remove(manifest.Id);
            checkedIds.Add(manifest.Id);
        }

        PluginManifest? FindDependency(string id)
        {
            var loaded = session.Find(id);
            if (!selection.TryGetValue(id, out var entry))
                return loaded is { Trust: PluginTrust.Bundled or PluginTrust.Development } ? loaded.Manifest : null;
            if (!entry.Enabled || !entry.Approved || entry.Source == PluginInventoryStore.BundledSource) return null;
            if (prepared.TryGetValue(id, out var package)) return package;

            var directory = IsManaged(entry) ? Path.Combine(userDirectory, id, entry.Version)
                : loaded is { Trust: PluginTrust.Trusted } ? loaded.Directory
                : session.Rejected.FirstOrDefault(plugin => plugin.Id == id && plugin.Trust == PluginTrust.Trusted
                    && plugin.Manifest?.Version == entry.Version)?.Directory;
            return directory is null ? null : PluginInventoryStore.ReadApprovedManifest(entry, userDirectory, directory);
        }
    }

    private void StagePackage(PreparedPluginPackage package, List<(string From, string To)> moved)
    {
        var manifest = package.Manifest;
        var parent = Path.Combine(userDirectory, manifest.Id);
        var destination = Path.Combine(parent, manifest.Version);
        if (!PluginFiles.IsInside(userDirectory, destination))
            throw new InvalidOperationException("The package destination is invalid.");

        Directory.CreateDirectory(userDirectory);
        PluginFiles.RejectLinksBetween(userDirectory, userDirectory);
        Directory.CreateDirectory(parent);
        PluginFiles.RejectLinksBetween(userDirectory, parent);
        if (File.Exists(Path.Combine(parent, PluginContracts.ManifestFileName)))
            throw new InvalidOperationException("A manually installed package already uses this ID.");
        if (PluginContent.ComputeHash(package.Directory) != package.ContentHash)
            throw new IOException("The prepared package changed after review.");
        if (Directory.Exists(destination))
        {
            PluginFiles.RejectLinksBetween(userDirectory, destination);
            if (PluginContent.ComputeHash(destination) != package.ContentHash)
                throw new InvalidOperationException("A different package already uses this ID and version.");
        }
        else
        {
            Directory.Move(package.Directory, destination);
            moved.Add((package.Directory, destination));
        }
    }

    /// <summary>Selects the previous approved package for the next start after verifying its files and dependencies.</summary>
    public void RestorePrevious(PluginInventoryEntry expected, PluginSession session)
    {
        if (bundled.ReadError is not null || bundled.Find(expected.Id) is not null)
            throw new InvalidOperationException("This ID is reserved for a bundled plugin.");

        var dropped = new List<(string Id, string Version)>();
        inventory.Update(current =>
        {
            var installed = current.Find(expected.Id);
            if (!IsManaged(installed) || !SameVersion(installed.Version, expected.Version) || installed.ContentHash != expected.ContentHash
                || installed.PreviousApproval is not { } previous || previous != expected.PreviousApproval)
                throw new PluginRegistrationException("The installed plugin changed. Refresh the Plugins page before restoring.");

            var restored = installed with
            {
                Version = previous.Version,
                ContentHash = previous.ContentHash,
                RetainedVersions = RetainReplacedVersion(installed, previous.Version, null, session),
                PreviousApproval = null,
            };
            var directory = Path.Combine(userDirectory, restored.Id, restored.Version);
            var manifest = PluginInventoryStore.ReadApprovedManifest(restored, userDirectory, directory);
            if (manifest is null || !manifest.Roles.Keys.Select(PluginRoles.Name).SequenceEqual(restored.Roles))
                throw new PluginRegistrationException("The previous package is missing or its contents no longer match the approval.");

            var selection = current.Entries.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
            selection[restored.Id] = restored with { Publisher = manifest.Publisher };
            CheckDependencies(selection, new Dictionary<string, PluginManifest>(StringComparer.Ordinal) { [restored.Id] = manifest }, session);
            dropped.AddRange(DroppedVersions(installed, selection[restored.Id]));
            return selection.Values;
        });
        DeleteVersions(dropped);
    }

    /// <summary>
    /// The replaced versions still needed: the one a restore can return to and the one this process loaded, which may still read
    /// assets or load assemblies from its folder. Older ones are dropped so that updates without a restart do not pile up.
    /// </summary>
    private static string[] RetainReplacedVersion(PluginInventoryEntry installed, string selectedVersion,
        PluginVersionApproval? previousApproval, PluginSession? session)
    {
        var loaded = session?.Find(installed.Id) is { Trust: PluginTrust.Trusted } plugin ? plugin.Manifest.Version : null;
        return [.. (installed.RetainedVersions ?? []).Append(installed.Version).Where(version => !SameVersion(version, selectedVersion)
            && (SameVersion(version, previousApproval?.Version) || SameVersion(version, loaded)))];
    }

    internal static bool SameVersion(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<(string Id, string Version)> DroppedVersions(PluginInventoryEntry? before, PluginInventoryEntry after) =>
        !IsManaged(before) ? [] : (before.RetainedVersions ?? []).Append(before.Version)
            .Except((after.RetainedVersions ?? []).Append(after.Version), StringComparer.OrdinalIgnoreCase)
            .Select(version => (after.Id, version));

    /// <summary>Deletes the folders of versions the committed inventory no longer lists; a folder still in use stays for later.</summary>
    private void DeleteVersions(IEnumerable<(string Id, string Version)> versions)
    {
        foreach (var (id, version) in versions)
        {
            var directory = Path.Combine(userDirectory, id, version);
            try
            {
                if (!Directory.Exists(directory) || !PluginFiles.IsInside(userDirectory, directory)) continue;
                PluginFiles.RejectLinksBetween(userDirectory, directory);
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning("Could not delete replaced plugin version {0} {1}: {2}", id, version, ex.Message);
            }
        }
    }

    public void Remove(string id)
    {
        if (bundled.ReadError is not null || bundled.Find(id) is not null)
            throw new InvalidOperationException("The plugin is not installed in the user inventory.");

        var staging = CreateStaging();
        var removed = new List<(string From, string To)>();
        var committed = false;
        try
        {
            inventory.Update(current =>
            {
                var entry = current.Find(id);
                if (!IsManaged(entry))
                    throw new InvalidOperationException("The plugin is not installed in the user inventory.");
                var dependants = FindDependants(current, id);
                if (dependants.Length > 0)
                    throw new PluginRegistrationException($"Remove the plugins that depend on '{id}' first: {string.Join(", ", dependants)}.");

                foreach (var version in (entry.RetainedVersions ?? []).Append(entry.Version))
                {
                    var destination = Path.Combine(userDirectory, id, version);
                    if (!Directory.Exists(destination)) continue;
                    if (!PluginFiles.IsInside(userDirectory, destination))
                        throw new InvalidOperationException("The package destination is invalid.");
                    PluginFiles.RejectLinksBetween(userDirectory, destination);
                    var removedFolder = Path.Combine(staging, version);
                    Directory.Move(destination, removedFolder);
                    removed.Add((destination, removedFolder));
                }
                return current.Entries.Where(item => item.Id != id);
            }, () =>
            {
                for (var index = removed.Count - 1; index >= 0; index--)
                {
                    var (from, to) = removed[index];
                    Directory.Move(to, from);
                }
            });
            committed = true;
        }
        finally
        {
            // Keep the staged copy if restoring the package failed.
            if (committed || removed.All(folder => !Directory.Exists(folder.To)))
            {
                try { Directory.Delete(staging, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Trace.TraceWarning("Could not clean up removed plugin staging directory: {0}", ex.Message);
                }
            }
        }
    }

    /// <summary>
    /// Display names of the installed packages whose manifest depends on <paramref name="id"/>. The manifests are read whether or not
    /// their contents still match the approval: a package changed after approval comes back once it is approved again.
    /// </summary>
    private string[] FindDependants(PluginInventory inventory, string id)
    {
        var source = new PluginSource(userDirectory, PluginTrust.Trusted);
        var dependants = new List<string>();
        foreach (var entry in inventory.Entries.Where(entry => entry.Id != id && entry.Source != PluginInventoryStore.BundledSource))
        {
            var directory = Path.Combine(userDirectory, entry.Id, entry.Version);
            if (!Directory.Exists(directory)) directory = Path.Combine(userDirectory, entry.Id);
            // A package with no folder left cannot load, so it depends on nothing.
            if (!Directory.Exists(directory)) continue;

            PluginManifest? manifest;
            try
            {
                PluginFiles.RejectLinksBetween(userDirectory, directory);
                manifest = PluginDiscovery.ReadFolder(directory, source).Manifest;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                manifest = null;
            }
            if (manifest is null || manifest.Id != entry.Id)
                throw new PluginRegistrationException(
                    $"The manifest of '{entry.Id}' could not be read, so its dependencies are unknown. Remove or repair '{entry.Id}' first.");
            if (manifest.DependsOn.Contains(id, StringComparer.Ordinal)) dependants.Add(manifest.DisplayName);
        }
        return dependants.Order(StringComparer.Ordinal).ToArray();
    }

    public static bool IsManaged([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] PluginInventoryEntry? entry) =>
        entry is { Approved: true, Source: InstalledSource, Roles: ["theme" or "connection" or "library"] };

    private string CreateStaging()
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(userDirectory))!;
        Directory.CreateDirectory(parent);
        return Directory.CreateDirectory(Path.Combine(parent, ".plugin-install-" + Guid.NewGuid().ToString("N"))).FullName;
    }

    private static void CopyDirectory(string source, string destination)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(source))
        {
            PluginFiles.RejectLinksBetween(source, path);
            var target = Path.Combine(destination, Path.GetFileName(path));
            if (Directory.Exists(path))
            {
                Directory.CreateDirectory(target);
                CopyDirectory(path, target);
            }
            else File.Copy(path, target);
        }
    }
}

public sealed class PreparedPluginPackage : IDisposable
{
    internal PreparedPluginPackage(PluginManifest manifest, string directory, string contentHash)
    {
        Manifest = manifest;
        Directory = directory;
        ContentHash = contentHash;
    }

    public PluginManifest Manifest { get; }
    internal string Directory { get; }
    internal string ContentHash { get; }

    public void Dispose()
    {
        if (System.IO.Directory.Exists(Directory)) System.IO.Directory.Delete(Directory, recursive: true);
    }
}
