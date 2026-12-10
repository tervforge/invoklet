using System.IO.Compression;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Invoklet.Avalonia.Themes;
using Invoklet.Contracts;
using Invoklet.Plugins;
using Invoklet.Plugins.Hosting;
using Invoklet.Services;
using Invoklet.Services.Preferences;
using Invoklet.Windows;
using Invoklet.Windows.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TextMateSharp.Grammars;
using Xunit;

namespace Invoklet.IntegrationTests.App.Windows;

public sealed class PreferencesPluginPackageTests
{
    private readonly PreferencesPluginsFixture _fixture = new();

    [AvaloniaFact]
    public async Task PluginsPage_InstallPackage_ChangesNothingUntilApprovedAndThenWaitsForRestart()
    {
        using var packages = new PluginPackageFolderFixture();
        var source = packages.WriteTheme(PluginPackageFolderFixture.Parent);
        var package = PluginPackageFolderFixture.Pack(source);
        var page = packages.CreatePage(packages.Load());
        var confirm = new Mock<Func<PluginManifest, Task<bool>>>();
        confirm.SetupSequence(ask => ask(It.IsAny<PluginManifest>())).ReturnsAsync(false).ReturnsAsync(true);
        var window = _fixture.CreateSut(page);

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            await page.InstallAsync(package, confirm.Object);
            Assert.Empty(packages.Store.Read().Entries);
            Assert.False(page.HasPendingRestart);

            await page.InstallAsync(package, confirm.Object);
            Dispatcher.UIThread.RunJobs();

            var text = PreferencesPluginsFixture.PageText(window);
            Assert.Contains("Pending restart", text);
            Assert.Contains("Will be enabled.", text);
            Assert.True(window.FindControl<Button>("RestartForPluginsButton")!.IsEffectivelyVisible);
            Assert.Equal(PluginContent.ComputeHash(source), Assert.Single(packages.Store.Read().Entries).ContentHash);
            confirm.Verify(ask => ask(It.Is<PluginManifest>(manifest => manifest.Id == PluginPackageFolderFixture.Parent)), Times.Exactly(2));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PluginsPage_CorruptedArchive_ShowsAnErrorWithoutAskingOrRevealingThePath()
    {
        using var packages = new PluginPackageFolderFixture();
        var archive = packages.WriteFile("broken.nupkg", "not an archive");
        var page = packages.CreatePage(PluginSession.Empty);
        var confirm = new Mock<Func<PluginManifest, Task<bool>>>();
        var window = _fixture.CreateSut(page);

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            await page.InstallAsync(archive, confirm.Object);
            Dispatcher.UIThread.RunJobs();

            var text = PreferencesPluginsFixture.PageText(window);
            Assert.Contains(text, line => line?.StartsWith("Could not update the plugin package.", StringComparison.Ordinal) == true);
            Assert.DoesNotContain(text, line => line?.Contains(packages.Root, StringComparison.Ordinal) == true);
            Assert.Empty(packages.Store.Read().Entries);
            confirm.Verify(ask => ask(It.IsAny<PluginManifest>()), Times.Never);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PluginsPage_RemoveWithAnInstalledDependant_IsBlockedAndNamesTheDependant()
    {
        using var packages = new PluginPackageFolderFixture();
        packages.Install(PluginPackageFolderFixture.Parent);
        packages.Install(PluginPackageFolderFixture.Child, dependsOn: PluginPackageFolderFixture.Parent);
        var session = packages.Load();
        var page = packages.CreatePage(session);
        var confirm = new Mock<Func<Task<bool>>>();
        confirm.Setup(ask => ask()).ReturnsAsync(true);
        var window = _fixture.CreateSut(page);

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            Assert.Equal(2, session.Loaded.Count);
            await page.RemoveAsync(Row(PluginPackageFolderFixture.Parent), confirm.Object);
            Dispatcher.UIThread.RunJobs();

            Assert.Contains("Remove the plugins that depend on 'example.theme.ocean' first: Reef.", PreferencesPluginsFixture.PageText(window));
            Assert.Equal(2, packages.Store.Read().Entries.Count);
            Assert.False(page.HasPendingRestart);

            await page.RemoveAsync(Row(PluginPackageFolderFixture.Child), confirm.Object);
            await page.RemoveAsync(Row(PluginPackageFolderFixture.Parent), confirm.Object);

            Assert.Empty(packages.Store.Read().Entries);
            Assert.True(page.HasPendingRestart);
            Assert.Equal(2, session.Loaded.Count);
            confirm.Verify(ask => ask(), Times.Exactly(3));
        }
        finally { window.Close(); }

        PluginStatusRow Row(string id) => page.Rows.Single(row => row.Id == id && row.Status == "Loaded");
    }

    [AvaloniaFact]
    public async Task PluginsPage_ChangedPackageContents_ShowsContentChangedAndIsApprovedAgainByReinstalling()
    {
        using var packages = new PluginPackageFolderFixture();
        var source = packages.Install(PluginPackageFolderFixture.Parent);
        packages.ChangeInstalled(PluginPackageFolderFixture.Parent);
        var page = packages.CreatePage(packages.Load());
        var remove = new Mock<Func<Task<bool>>>();
        remove.Setup(ask => ask()).ReturnsAsync(true);
        var install = new Mock<Func<PluginManifest, Task<bool>>>();
        install.Setup(ask => ask(It.IsAny<PluginManifest>())).ReturnsAsync(true);
        var window = _fixture.CreateSut(page);

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            var text = PreferencesPluginsFixture.PageText(window);
            Assert.Contains("Content changed", text);
            Assert.Contains("Remove the plugin and install its package again to approve the new contents.", text);
            Assert.DoesNotContain(text, line => line?.Contains(packages.Root, StringComparison.Ordinal) == true);
            Assert.NotNull(PreferencesPluginsFixture.VisibleButton(window, "Remove Ocean"));

            await page.RemoveAsync(page.Rows.Single(row => row.Status == "Content changed"), remove.Object);
            await page.InstallAsync(PluginPackageFolderFixture.Pack(source), install.Object);

            Assert.Equal(PluginContent.ComputeHash(source), Assert.Single(packages.Store.Read().Entries).ContentHash);
            Assert.Single(packages.Load().Loaded);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PluginsPage_InstallFromFeed_DownloadsTheCompatibleVersionAndWaitsForRestart()
    {
        using var packages = new PluginPackageFolderFixture();
        var package = File.ReadAllBytes(PluginPackageFolderFixture.Pack(packages.WriteTheme(PluginPackageFolderFixture.Parent)));
        var feed = new Mock<IPluginFeed>();
        feed.Setup(item => item.ListAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PluginFeedPackage(PluginPackageFolderFixture.Parent, "Ocean", "A theme.", "1.0.0")]);
        feed.Setup(item => item.GetVersionsAsync(PluginPackageFolderFixture.Parent, It.IsAny<CancellationToken>())).ReturnsAsync(["1.0.0"]);
        feed.Setup(item => item.DownloadAsync(PluginPackageFolderFixture.Parent, "1.0.0", It.IsAny<CancellationToken>())).ReturnsAsync(package);
        var page = packages.CreatePage(packages.Load(), feed.Object);
        var confirm = new Mock<Func<PluginManifest, string, string?, Task<bool>>>();
        confirm.Setup(ask => ask(It.IsAny<PluginManifest>(), It.IsAny<string>(), It.IsAny<string?>())).ReturnsAsync(true);
        var window = _fixture.CreateSut(page);

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            // Opening the page checks the feed too, so the check is over when the listing is shown and the feed is idle.
            window.FindControl<Button>("RefreshPluginsButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Run(async () =>
            {
                while (await Dispatcher.UIThread.InvokeAsync(() => page.IsFeedBusy || page.FeedPackages.Count == 0))
                    await Task.Delay(10, TestContext.Current.CancellationToken);
            }).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("A theme.", PreferencesPluginsFixture.PageText(window));

            await page.InstallFromFeedAsync(Assert.Single(page.FeedPackages), confirm.Object, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();

            var text = PreferencesPluginsFixture.PageText(window);
            Assert.Contains("Pending restart", text);
            Assert.True(window.FindControl<Button>("RestartForPluginsButton")!.IsEffectivelyVisible);
            Assert.Equal(PluginContent.ComputeHash(Path.Combine(packages.Root, "source", PluginPackageFolderFixture.Parent)),
                Assert.Single(packages.Store.Read().Entries).ContentHash);
            confirm.Verify(ask => ask(It.Is<PluginManifest>(manifest => manifest.Version == "1.0.0"),
                It.Is<string>(path => Path.GetFileName(path) == "example.theme.ocean.1.0.0.nupkg"), null), Times.Once);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true, "2.0.0")]
    [InlineData(false, "1.0.0")]
    public async Task InstallFromFeedAsync_NewerCompatibleVersion_SelectedOnlyWhenApproved(bool approve, string expectedVersion)
    {
        using var packages = new PluginPackageFolderFixture();
        packages.Install(PluginPackageFolderFixture.Parent);
        var session = packages.Load();
        var page = packages.CreatePage(session, packages.FeedWithUpdate());
        var confirm = new Mock<Func<PluginManifest, string, string?, Task<bool>>>(MockBehavior.Strict);
        confirm.Setup(ask => ask(It.Is<PluginManifest>(manifest => manifest.Version == "2.0.0"), It.IsAny<string>(), It.IsAny<string?>()))
            .ReturnsAsync(approve);
        var window = _fixture.CreateSut(page);

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            await page.BrowseAsync(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            var button = PreferencesPluginsFixture.VisibleButton(window, "Update Ocean");

            await page.InstallFromFeedAsync(Assert.IsType<PluginStatusRow>(button.DataContext).Update!, confirm.Object, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(approve, page.HasPendingRestart);
            var active = Assert.Single(session.Loaded);
            Assert.Equal("1.0.0", active.Manifest.Version);
            Assert.True(File.Exists(Path.Combine(active.Directory, "theme.json")));
            Assert.Equal(expectedVersion, Assert.Single(packages.Store.Read().Entries).Version);
            var restarted = packages.Load();
            Assert.Empty(restarted.Rejected);
            Assert.Equal(expectedVersion, Assert.Single(restarted.Loaded).Manifest.Version);
            if (approve) Assert.Contains("Will update from 1.0.0 to 2.0.0.", PreferencesPluginsFixture.PageText(window));
            confirm.Verify(ask => ask(It.IsAny<PluginManifest>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Once);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true, "2.0.0")]
    [InlineData(false, "1.0.0")]
    public async Task InstallFromFeedAsync_UpdateWithAnInstalledDependency_UpdatesItTooWhenTheFeedHasANewerVersion(
        bool newerDependency, string expectedDependencyVersion)
    {
        // Arrange
        const string parent = PluginPackageFolderFixture.Parent, child = PluginPackageFolderFixture.Child;
        using var packages = new PluginPackageFolderFixture();
        packages.Install(child);
        packages.Install(parent, child);
        var nextParent = File.ReadAllBytes(PluginPackageFolderFixture.Pack(packages.WriteTheme(parent, child, "2.0.0")));
        var nextChild = File.ReadAllBytes(PluginPackageFolderFixture.Pack(packages.WriteTheme(child, version: "2.0.0")));
        var feed = new Mock<IPluginFeed>(MockBehavior.Strict);
        feed.Setup(item => item.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new PluginFeedPackage(parent, "Ocean", "A theme.", "2.0.0"),
            new PluginFeedPackage(child, "Reef", "A theme.", newerDependency ? "2.0.0" : "1.0.0")]);
        feed.Setup(item => item.GetVersionsAsync(parent, It.IsAny<CancellationToken>())).ReturnsAsync(["2.0.0", "1.0.0"]);
        feed.Setup(item => item.GetVersionsAsync(child, It.IsAny<CancellationToken>()))
            .ReturnsAsync(newerDependency ? ["2.0.0", "1.0.0"] : ["1.0.0"]);
        feed.Setup(item => item.DownloadAsync(parent, "2.0.0", It.IsAny<CancellationToken>())).ReturnsAsync(nextParent);
        feed.Setup(item => item.DownloadAsync(child, "2.0.0", It.IsAny<CancellationToken>())).ReturnsAsync(nextChild);
        var page = packages.CreatePage(packages.Load(), feed.Object);
        var asked = new List<(string Id, string? UpdatingFrom)>();
        await page.BrowseAsync(TestContext.Current.CancellationToken);

        // Act
        await page.InstallFromFeedAsync(page.FeedPackages.Single(row => row.Package.Id == parent), (manifest, _, updatingFrom) =>
        {
            asked.Add((manifest.Id, updatingFrom));
            return Task.FromResult(true);
        }, TestContext.Current.CancellationToken);

        // Assert
        var entries = packages.Store.Read().Entries;
        Assert.Equal("2.0.0", entries.Single(entry => entry.Id == parent).Version);
        Assert.Equal(expectedDependencyVersion, entries.Single(entry => entry.Id == child).Version);
        List<(string, string?)> expectedQuestions = newerDependency ? [(child, "1.0.0"), (parent, "1.0.0")] : [(parent, "1.0.0")];
        Assert.Equal(expectedQuestions, asked);
        var restarted = packages.Load();
        Assert.Empty(restarted.Rejected);
        Assert.Equal(expectedDependencyVersion, restarted.Find(child)?.Manifest.Version);
    }

    [AvaloniaFact]
    public async Task PluginsPage_PendingUpdate_CanBeDisabledBeforeItsFirstRun()
    {
        using var packages = new PluginPackageFolderFixture();
        var id = PluginPackageFolderFixture.Parent;
        packages.Install(id);
        var session = packages.Load();
        packages.InstallUpdate();
        var window = _fixture.CreateSut(packages.CreatePage(session));

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            var disable = PreferencesPluginsFixture.VisibleButton(window, "Disable Ocean");
            var row = Assert.IsType<PluginStatusRow>(disable.DataContext);
            Assert.Equal("2.0.0", row.Version);
            Assert.Equal("Pending restart", row.Status);

            await PreferencesPluginsFixture.ClickAndWaitForRowsAsync(window, disable);

            var selected = Assert.Single(packages.Store.Read().Entries);
            Assert.Equal("2.0.0", selected.Version);
            Assert.False(selected.Enabled);
            Assert.Equal("1.0.0", session.Find(id)?.Manifest.Version);
            var rejected = Assert.Single(packages.Load().Rejected);
            Assert.Equal("2.0.0", rejected.Manifest?.Version);
            Assert.Contains(rejected.Diagnostics, diagnostic => diagnostic.Code == PluginDiagnosticCode.PluginDisabled);
            var enable = PreferencesPluginsFixture.VisibleButton(window, "Enable Ocean");
            Assert.Equal("2.0.0", Assert.IsType<PluginStatusRow>(enable.DataContext).Version);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task PluginsPage_FailedUpdate_OffersToRestoreTheApprovedVersion(bool missingPackage, bool restore)
    {
        using var packages = new PluginPackageFolderFixture();
        packages.Install(PluginPackageFolderFixture.Parent);
        packages.Install(PluginPackageFolderFixture.Child, dependsOn: PluginPackageFolderFixture.Parent);
        packages.InstallBrokenUpdate(missingPackage);
        var session = packages.Load();
        Assert.Empty(session.Loaded);
        var page = packages.CreatePage(session);
        var window = _fixture.CreateSut(page);

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            page.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(PluginsPageViewModel.HasPendingRestart) && page.HasPendingRestart)
                    pending.TrySetResult();
            };

            var button = PreferencesPluginsFixture.VisibleButton(window, page.Rows.Single(row => row.CanRestore).RestoreAutomationName);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dialog = Assert.IsType<PluginPackageConfirmationDialog>(Assert.Single(window.OwnedWindows));
            var layout = Assert.IsType<DialogLayout>(dialog.Content);
            Assert.Contains("1.0.0", layout.Message);
            var buttons = Assert.IsType<StackPanel>(layout.Actions).Children.OfType<Button>();
            var answer = Assert.Single(buttons, item => Equals(item.Content, restore ? "Restore" : "Cancel"));
            answer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            if (restore)
            {
                await pending.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
                var restarted = packages.Load();
                Assert.Empty(restarted.Rejected);
                Assert.Equal("1.0.0", restarted.Find(PluginPackageFolderFixture.Parent)?.Manifest.Version);
                Assert.True(restarted.IsLoaded(PluginPackageFolderFixture.Child));
            }
            else
            {
                Assert.False(page.HasPendingRestart);
                Assert.Equal("2.0.0", packages.Store.Read().Entries.Single(entry => entry.Id == PluginPackageFolderFixture.Parent).Version);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PluginsPage_FeedUnreachable_ShowsTheReasonAndKeepsInstalledPlugins()
    {
        using var packages = new PluginPackageFolderFixture();
        packages.Install(PluginPackageFolderFixture.Parent);
        var feed = new Mock<IPluginFeed>();
        feed.Setup(item => item.ListAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new PluginFeedException(PluginFeedError.Unreachable));
        var page = packages.CreatePage(packages.Load(), feed.Object);
        var window = _fixture.CreateSut(page);

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            await page.BrowseAsync(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();

            var text = PreferencesPluginsFixture.PageText(window);
            Assert.Contains("The plugin feed could not be reached. Check the connection and try again.", text);
            Assert.Contains("Ocean", text);
            Assert.Single(packages.Store.Read().Entries);
        }
        finally { window.Close(); }
    }
}

/// <summary>The Preferences window with the services its view model needs mocked; the Plugins page model is the test's own.</summary>
public sealed class PreferencesPluginsFixture
{
    public Mock<IThemeService> Theme { get; } = new();
    public Mock<IPreferencesService> Preferences { get; } = new();

    public PreferencesPluginsFixture()
    {
        var settings = new AppSettings();
        Theme.SetupGet(service => service.CurrentTheme).Returns(new ActiveTheme(
            new InterfaceTheme("Test", ThemeVariant.Light, false), new EditorTheme("Test", ThemeName.LightPlus, false)));
        Theme.SetupGet(service => service.InterfaceThemes).Returns([]);
        Theme.SetupGet(service => service.EditorThemes).Returns([]);
        Preferences.SetupGet(service => service.Keyboard).Returns(settings.Keyboard);
        Preferences.SetupGet(service => service.Experimental).Returns(settings.Experimental);
        Preferences.SetupGet(service => service.Editor).Returns(settings.Editor);
        Preferences.SetupGet(service => service.Session).Returns(settings.Session);
        Preferences.SetupGet(service => service.CSharp).Returns(settings.CSharp);
        Preferences.SetupGet(service => service.Logging).Returns(settings.Logging);
    }

    public PreferencesWindow CreateSut(PluginsPageViewModel plugins) =>
        new(new PreferencesWindowViewModel(Theme.Object, Preferences.Object, new LanguageHostRegistry(), pluginsPage: plugins));

    public static async Task ShowPluginsAsync(PreferencesWindow window)
    {
        window.Show();
        var viewModel = (PreferencesWindowViewModel)window.DataContext!;
        viewModel.SelectedNode = viewModel.Nodes.Single(node => node.Id == "plugins");
        await viewModel.PluginsPage.RefreshAsync();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>The visible button, switch included, that screen readers announce as <paramref name="name"/>.</summary>
    public static Button VisibleButton(PreferencesWindow window, string name) => Assert.Single(window.GetVisualDescendants().OfType<Button>(),
        button => button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name);

    public static async Task ClickAndWaitForRowsAsync(PreferencesWindow window, Button button)
    {
        var page = ((PreferencesWindowViewModel)window.DataContext!).PluginsPage;
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.PropertyChanged += OnPropertyChanged;
        try
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await refreshed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            page.PropertyChanged -= OnPropertyChanged;
        }

        void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(PluginsPageViewModel.Rows)) refreshed.TrySetResult();
        }
    }

    public static string?[] PageText(PreferencesWindow window) =>
        window.FindControl<StackPanel>("PluginsSettingsPage")!.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text).ToArray();
}

/// <summary>A temporary user plugin folder and inventory with theme packages written, installed and loaded through the real installer and loader.</summary>
public sealed class PluginPackageFolderFixture : IDisposable
{
    public const string Parent = "example.theme.ocean";
    public const string Child = "example.theme.reef";

    public string Root { get; } = Directory.CreateTempSubdirectory("Invoklet-plugins-page-").FullName;
    public PluginInventoryStore Store => new(Path.Combine(Root, PluginInventory.FileName));
    private string UserDirectory => Path.Combine(Root, "plugins");
    private PluginPackageInstaller Installer => new(UserDirectory, Store, BundledPluginCatalog.Empty, new Version(1, 0));

    public string WriteTheme(string id, string? dependsOn = null, string version = "1.0.0", string? minimumInvoklet = null)
    {
        var name = id == Parent ? "Ocean" : "Reef";
        var package = Directory.CreateDirectory(Path.Combine(Root, "source", id)).FullName;
        var dependency = dependsOn is null ? "" : $$""","dependsOn":["{{dependsOn}}"]""";
        var minimum = minimumInvoklet is null ? "" : $",\"minAppVersion\":\"{minimumInvoklet}\"";
        File.WriteAllText(Path.Combine(package, PluginContracts.ManifestFileName), $$"""
            {"id":"{{id}}","version":"{{version}}","displayName":"{{name}}","roles":{"theme":1},"assets":{"themes":["theme.json"]}{{dependency}}{{minimum}}}
            """);
        File.WriteAllText(Path.Combine(package, "theme.json"), $$"""
            {"id":"{{id}}","name":"{{name}}","extends":"{{dependsOn ?? "invoklet.theme.midnight"}}"}
            """);
        return package;
    }

    public string WriteFile(string name, string contents)
    {
        var path = Path.Combine(Root, name);
        File.WriteAllText(path, contents);
        return path;
    }

    public string Install(string id, string? dependsOn = null)
    {
        var source = WriteTheme(id, dependsOn);
        var installer = Installer;
        using var package = installer.PrepareArchive(Pack(source));
        installer.Install(package);
        return source;
    }

    /// <summary>Packs a package folder as a NuGet package with its files under <c>plugin/</c>, beside the folder.</summary>
    public static string Pack(string source)
    {
        var path = source + ".nupkg";
        File.Delete(path);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var file in Directory.EnumerateFiles(source))
            archive.CreateEntryFromFile(file, "plugin/" + Path.GetFileName(file));
        return path;
    }

    public void InstallUpdate(bool broken = false)
    {
        var source = WriteTheme(Parent, version: "2.0.0");
        if (broken) File.WriteAllText(Path.Combine(source, "theme.json"), "{");
        var installer = Installer;
        using var package = installer.PrepareArchive(Pack(source));
        installer.InstallFromFeed([package], Load(), [Store.Read().Entries.Single(entry => entry.Id == Parent)]);
    }

    public void InstallBrokenUpdate(bool missingPackage)
    {
        InstallUpdate(broken: true);
        if (missingPackage) Directory.Delete(Path.Combine(UserDirectory, Parent, "2.0.0"), recursive: true);
    }

    public IPluginFeed FeedWithUpdate()
    {
        const string packageId = "tervforge." + Parent;
        var incompatible = File.ReadAllBytes(Pack(WriteTheme(Parent, version: "3.0.0", minimumInvoklet: "9.0.0")));
        var compatible = File.ReadAllBytes(Pack(WriteTheme(Parent, version: "2.0.0")));
        var feed = new Mock<IPluginFeed>(MockBehavior.Strict);
        feed.Setup(item => item.ListAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PluginFeedPackage(packageId, "Ocean", "A theme.", "3.0.0")]);
        feed.Setup(item => item.GetVersionsAsync(packageId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(["3.0.0", "2.0.0", "1.0.0"]);
        feed.Setup(item => item.DownloadAsync(packageId, "3.0.0", It.IsAny<CancellationToken>())).ReturnsAsync(incompatible);
        feed.Setup(item => item.DownloadAsync(packageId, "2.0.0", It.IsAny<CancellationToken>())).ReturnsAsync(compatible);
        return feed.Object;
    }

    public void ChangeInstalled(string id) =>
        File.AppendAllText(Path.Combine(UserDirectory, id, "1.0.0", "theme.json"), " ");

    public PluginSession Load() => new PluginLoader(new PluginLoaderOptions
    {
        ApplicationVersion = new Version(1, 0),
        UserDirectory = UserDirectory,
        Inventory = Store.Read(),
        NativeLibraryCacheDirectory = Path.Combine(Root, "native"),
    }, [new ThemeCatalog()], NullLoggerFactory.Instance).Load();

    public PluginsPageViewModel CreatePage(PluginSession session, IPluginFeed? feed = null) => new(session, Store.Read, () => Task.CompletedTask,
        setEnabled: (id, enabled) => Store.SetEnabled(id, enabled, BundledPluginCatalog.Empty, session: session, userDirectory: UserDirectory),
        createInstaller: () => Installer,
        createFeed: feed is null ? null : () => new PluginFeedResolver(feed, new Version(1, 0), BundledPluginCatalog.Empty));

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
