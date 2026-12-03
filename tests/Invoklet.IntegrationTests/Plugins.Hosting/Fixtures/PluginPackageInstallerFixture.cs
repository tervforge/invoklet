using System.IO.Compression;
using Invoklet.Plugins;
using Invoklet.Plugins.Hosting;
using Invoklet.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Invoklet.IntegrationTests;

/// <summary>A temporary user plugin folder and inventory with theme packages installed through the real installer.</summary>
public sealed class PluginPackageInstallerFixture : IDisposable
{
    public const string Parent = "example.theme.ocean";
    public const string Child = "example.theme.reef";

    private readonly string _root = Directory.CreateTempSubdirectory("Invoklet-installer-").FullName;
    private string UserDirectory => Path.Combine(_root, "plugins");

    public PluginInventoryStore Store => new(Path.Combine(_root, PluginInventory.FileName));

    private static Version ApplicationVersion { get; } = new(1, 0);

    public PluginPackageInstaller CreateSut() => new(UserDirectory, Store, BundledPluginCatalog.Empty, ApplicationVersion);

    public PluginSession Load() => new PluginLoader(new PluginLoaderOptions
    {
        ApplicationVersion = ApplicationVersion,
        UserDirectory = UserDirectory,
        Inventory = Store.Read(),
        NativeLibraryCacheDirectory = Path.Combine(_root, "native"),
    }, [new ThemeCatalog()], NullLoggerFactory.Instance).Load();

    public string InstalledDirectory(string id, string version = "1.0.0") => Path.Combine(UserDirectory, id, version);

    public void Install(string id, string name, string? dependsOn = null, string? minimumInvoklet = null, int contract = PluginContracts.Theme)
    {
        var installer = CreateSut();
        using var package = installer.PrepareArchive(PackTheme(id, "1.0.0", name, dependsOn, minimumInvoklet, contract));
        installer.Install(package);
    }

    public PluginInventoryEntry UpdateTheme(string id, string version = "2.0.0", PluginSession? session = null, bool broken = false)
    {
        var current = Store.Read().Entries.Single(entry => entry.Id == id);
        var installer = CreateSut();
        using var package = installer.PrepareArchive(PackTheme(id, version, "Updated theme", broken: broken));
        installer.InstallFromFeed([package], session ?? PluginSession.Empty, [current]);
        return Store.Read().Entries.Single(entry => entry.Id == id);
    }

    public string PackTheme(string id, string version, string name, string? dependsOn = null, string? minimumInvoklet = null,
        int contract = PluginContracts.Theme, bool broken = false)
    {
        var source = Directory.CreateDirectory(Path.Combine(_root, "source", id, version)).FullName;
        var dependency = dependsOn is null ? "" : $$""","dependsOn":["{{dependsOn}}"]""";
        var minimum = minimumInvoklet is null ? "" : $",\"minAppVersion\":\"{minimumInvoklet}\"";
        File.WriteAllText(Path.Combine(source, PluginContracts.ManifestFileName), $$"""
            {"id":"{{id}}","version":"{{version}}","displayName":"{{name}}","roles":{"theme":{{contract}}},"assets":{"themes":["theme.json"]}{{dependency}}{{minimum}}}
            """);
        File.WriteAllText(Path.Combine(source, "theme.json"), broken ? "{" : $$"""
            {"id":"{{id}}","name":"{{name}}","extends":"invoklet.theme.midnight"}
            """);
        var path = source + ".nupkg";
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var file in Directory.EnumerateFiles(source))
                archive.CreateEntryFromFile(file, "plugin/" + Path.GetFileName(file));
        return path;
    }

    public void OccupyDestination(string id, string version) =>
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(InstalledDirectory(id, version)).FullName, "other.txt"), "other");

    /// <summary>Packs a library plugin (code that connectors share), with or without the entry assembly its manifest names.</summary>
    public string PackLibrary(string id, bool withEntryAssembly)
    {
        var path = Path.Combine(_root, id + ".nupkg");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var writer = new StreamWriter(archive.CreateEntry("plugin/" + PluginContracts.ManifestFileName).Open()))
            writer.Write($$$"""
                {"id":"{{{id}}}","version":"1.0.0","displayName":"Shared","roles":{"library":1},"entry":{"assembly":"Shared.dll","type":"Shared.Plugin"}}
                """);
        // Installing never loads the assembly, so any bytes stand in for it.
        if (withEntryAssembly)
            using (var writer = new StreamWriter(archive.CreateEntry("plugin/Shared.dll").Open()))
                writer.Write("MZ");
        return path;
    }

    /// <summary>Edits a file of an installed package after it was approved.</summary>
    public void ChangeInstalled(string id) => File.AppendAllText(Path.Combine(InstalledDirectory(id), "theme.json"), " ");

    public void CorruptInstalledManifest(string id) =>
        File.WriteAllText(Path.Combine(InstalledDirectory(id), PluginContracts.ManifestFileName), "{");

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
