using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Invoklet.Avalonia.Themes;
using Invoklet.Contracts;
using Invoklet.Plugins;
using Invoklet.Plugins.Hosting;
using Invoklet.Runtime.UI.Tests.Infrastructure;
using Invoklet.Services;
using Invoklet.Services.Preferences;
using Invoklet.Windows;
using Invoklet.Windows.Models;
using Moq;
using TextMateSharp.Grammars;
using Xunit;

namespace Invoklet.Runtime.UI.Tests.App.Windows;

public sealed class PreferencesPluginsTests
{
    private readonly PreferencesPluginsFixture _fixture = new();

    [AvaloniaFact]
    public void InterfacePage_ShowsTheMissingSavedThemeAndKeepsItsSelection()
    {
        var appearance = new AppearanceSettings { LightInterfaceTheme = "invoklet.theme.vscode-light" };
        _fixture.Preferences.SetupGet(service => service.Appearance).Returns(appearance);
        var fallback = BuiltInInterfaceThemes.All.Single(theme => !theme.IsDark);
        _fixture.Theme.SetupGet(service => service.CurrentTheme).Returns(new ActiveTheme(
            fallback, new EditorTheme("Light+", ThemeName.Light, false)));
        using var model = new PreferencesWindowViewModel(_fixture.Theme.Object, _fixture.Preferences.Object, new LanguageHostRegistry());
        var window = new PreferencesWindow(model);
        window.Show();
        try
        {
            model.SelectedNode = model.Nodes.Single(node => node.Id == "interface");
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), block => block.IsEffectivelyVisible
                && block.Text is { } message && message.Contains("invoklet.theme.vscode-light", StringComparison.Ordinal)
                && message.Contains(fallback.DisplayName, StringComparison.Ordinal));
            Assert.Equal("invoklet.theme.vscode-light", appearance.LightInterfaceTheme);
            _fixture.Theme.Verify(service => service.SetInterfaceTheme(It.IsAny<InterfaceTheme>()), Times.Never);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void InstallConfirmation_ConnectorShowsPublisherAndExecutionPermissions()
    {
        var manifest = PluginManifestReader.Read("""
            {"id":"test.connector","version":"1.2.3","displayName":"Example Connector","publisher":"Example Studio",
             "roles":{"connection":1},"entry":{"assembly":"Example.dll","type":"Example.Plugin"}}
            """).Manifest!;

        var window = PluginPackageConfirmationDialog.ForInstall(manifest, "example.nupkg");
        var layout = Assert.IsType<DialogLayout>(window.Content);

        Assert.Equal(DialogKind.Warning, layout.Kind);
        Assert.Contains("Example Connector", layout.Message);
        Assert.Contains("1.2.3", layout.Message);
        Assert.Contains("Example Studio", layout.Message);
        Assert.Contains("example.nupkg", layout.Message);
        Assert.Contains("same permissions as Invoklet", layout.Message);
        var buttons = Assert.IsType<StackPanel>(layout.Actions).Children.OfType<Button>();
        Assert.Equal("Cancel", Assert.Single(buttons, button => button.IsDefault).Content);
    }

    [AvaloniaTheory]
    [InlineData("invoklet.theme.midnight")]
    [InlineData("invoklet.theme.warm-light")]
    public void PluginConfirmation_UsesTheActiveThemePanelBackground(string themeId)
    {
        var dialog = new PluginPackageConfirmationDialog("Install plugin?", "Example plugin", "Approve and install");
        dialog.Styles.Add(new InvokletTheme());
        dialog.RequestedThemeVariant = TestInterfaceThemes.GetVariant(themeId);

        dialog.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.True(dialog.TryFindResource("Invoklet.Panel.BackgroundBrush", dialog.ActualThemeVariant, out var resource));
            Assert.Same(Assert.IsAssignableFrom<IBrush>(resource), dialog.Background);
        }
        finally
        {
            dialog.Close();
        }
    }

    [AvaloniaFact]
    public async Task PluginsPage_BundledThemeToggle_ShowsDesiredStateAndKeepsTheCurrentSession()
    {
        var manifest = PluginManifestReader.Read("""
            {"id":"test.theme","version":"1.0.0","displayName":"Example theme","roles":{"theme":1}}
            """).Manifest!;
        var session = new PluginSession([new LoadedPlugin(manifest, "/plugins/theme", PluginTrust.Bundled, [])], []);
        var inventory = PluginInventory.Empty;
        var page = new PluginsPageViewModel(session, () => inventory, () => Task.CompletedTask,
            setEnabled: (id, enabled) => inventory = enabled ? PluginInventory.Empty : new PluginInventory(
                [new PluginInventoryEntry(id, manifest.Version, ["theme"], PluginInventoryStore.BundledSource, null,
                    new string('a', 64), "none", Enabled: false, Approved: false)]));
        var window = _fixture.CreateSut(page);

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            Assert.Contains("Content verified", PreferencesPluginsFixture.PageText(window));

            await ClickToggleAsync("Disable");
            Assert.Single(session.Loaded);
            Assert.True(page.HasPendingRestart);
            Assert.Contains("Will be disabled.", PreferencesPluginsFixture.PageText(window));

            await ClickToggleAsync("Enable");
            Assert.False(page.HasPendingRestart);
            Assert.Empty(inventory.Entries);
        }
        finally { window.Close(); }

        async Task ClickToggleAsync(string label)
        {
            var button = Assert.Single(window.GetVisualDescendants().OfType<Button>(),
                item => item.IsEffectivelyVisible && AutomationProperties.GetName(item) == $"{label} Example theme");
            await PreferencesPluginsFixture.ClickAndWaitForRowsAsync(window, button);
        }
    }

    [AvaloniaFact]
    public async Task PluginsPage_RejectedPlugin_ShowsSafeReasonAndMetadata()
    {
        var manifest = PluginManifestReader.Read("""
            {"id":"test.plugin","version":"1.0.0","displayName":"Example plugin","roles":{"theme":1}}
            """).Manifest!;
        var diagnostic = PluginDiagnostic.Error(manifest.Id, PluginDiagnosticCode.RegistrationFailed,
            "The plugin failed to initialize.", "Private path /home/person/plugins and token=secret-value");
        var session = new PluginSession([], [new RejectedPlugin(manifest.Id, manifest, "/home/person/plugins", PluginTrust.Trusted, [diagnostic])]);
        var window = _fixture.CreateSut(new PluginsPageViewModel(session, () => PluginInventory.Empty, () => Task.CompletedTask));

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);

            var text = PreferencesPluginsFixture.PageText(window);
            Assert.Contains("Example plugin", text);
            Assert.Contains("test.plugin", text);
            Assert.Contains("1.0.0 · theme · Trusted", text);
            Assert.Contains("Rejected", text);
            Assert.Contains("The plugin failed to initialize.", text);
            Assert.DoesNotContain(text, line => line?.Contains("/home/person", StringComparison.Ordinal) == true);
            Assert.DoesNotContain(text, line => line?.Contains("secret-value", StringComparison.Ordinal) == true);
            Assert.False(window.FindControl<Button>("RestartForPluginsButton")!.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PluginsPage_StartupArgumentError_IsShownFirst()
    {
        var window = _fixture.CreateSut(new PluginsPageViewModel(PluginSession.Empty, () => PluginInventory.Empty, () => Task.CompletedTask,
            "--plugins-dev requires a directory."));

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);

            Assert.Contains("--plugins-dev requires a directory.", PreferencesPluginsFixture.PageText(window));
            Assert.False(window.FindControl<Button>("RestartForPluginsButton")!.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Search_BeforeThePageWasOpened_FindsAPluginByName()
    {
        var manifest = PluginManifestReader.Read("""
            {"id":"test.plugin","version":"1.0.0","displayName":"Example plugin","roles":{"theme":1}}
            """).Manifest!;
        var session = new PluginSession([new LoadedPlugin(manifest, "/plugins/test", PluginTrust.Trusted, [])], []);
        var window = _fixture.CreateSut(new PluginsPageViewModel(session, () => PluginInventory.Empty, () => Task.CompletedTask));

        try
        {
            window.Show();
            var viewModel = (PreferencesWindowViewModel)window.DataContext!;
            viewModel.FilterText = "Example plugin";
            await viewModel.PluginsPage.RefreshAsync();
            Dispatcher.UIThread.RunJobs();

            Assert.Contains(viewModel.Nodes, node => node.Id == "plugins");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PluginsPage_PluginFolderDisappears_RefreshShowsTheReasonWhileKeepingTheLoadedEntry()
    {
        var manifest = PluginManifestReader.Read("""
            {"id":"test.plugin","version":"1.0.0","displayName":"Example plugin","roles":{"theme":1}}
            """).Manifest!;
        var session = new PluginSession([new LoadedPlugin(manifest, "/plugins/test", PluginTrust.Trusted, [])], []);
        var inventory = new PluginInventory([new PluginInventoryEntry(manifest.Id, manifest.Version, ["theme"], "fixture", null,
            new string('a', 64), "none", Enabled: true, Approved: true)]);
        var exists = true;
        var window = _fixture.CreateSut(new PluginsPageViewModel(session, () => inventory, () => Task.CompletedTask,
            directoryExists: _ => exists));

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            Assert.DoesNotContain("The plugin folder is missing.", PreferencesPluginsFixture.PageText(window));
            exists = false;

            await PreferencesPluginsFixture.ClickAndWaitForRowsAsync(window, window.FindControl<Button>("RefreshPluginsButton")!);

            var text = PreferencesPluginsFixture.PageText(window);
            Assert.Contains("Loaded", text);
            Assert.Contains("Pending restart", text);
            Assert.Contains("The plugin folder is missing.", text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task PluginsPage_InventoryChanges_ShowsPendingStateAndInvokesRestartAfterClosingPreferences()
    {
        var inventory = PluginInventory.Empty;
        var restart = new Mock<Func<Task>>();
        restart.Setup(run => run()).Returns(Task.CompletedTask);
        var window = _fixture.CreateSut(new PluginsPageViewModel(PluginSession.Empty, () => inventory, restart.Object));

        try
        {
            await PreferencesPluginsFixture.ShowPluginsAsync(window);
            var restartButton = window.FindControl<Button>("RestartForPluginsButton")!;
            Assert.False(restartButton.IsEffectivelyVisible);
            inventory = new PluginInventory([new PluginInventoryEntry("test.plugin", "2.0.0", ["theme"], "fixture", null,
                new string('a', 64), "none", Enabled: true, Approved: true)]);
            await PreferencesPluginsFixture.ClickAndWaitForRowsAsync(window, window.FindControl<Button>("RefreshPluginsButton")!);

            Assert.True(restartButton.IsEffectivelyVisible);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == "Pending restart");

            restartButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.False(window.IsVisible);
            restart.Verify(run => run(), Times.Once);
        }
        finally { if (window.IsVisible) window.Close(); }
    }

    [AvaloniaFact]
    public void UpdateConfirmation_ShowsBothVersionsAndRequiresApproval()
    {
        var manifest = PluginManifestReader.Read("""
            {"id":"test.connector","version":"2.0.0","displayName":"Example Connector",
             "roles":{"connection":1},"entry":{"assembly":"Example.dll","type":"Example.Plugin"}}
            """).Manifest!;

        var dialog = PluginPackageConfirmationDialog.ForInstall(manifest, "example.nupkg", updatingFrom: "1.0.0");
        var layout = Assert.IsType<DialogLayout>(dialog.Content);

        Assert.Equal("Update plugin?", layout.Heading);
        Assert.Contains("Version: 1.0.0 → 2.0.0", layout.Message);
        Assert.Contains("take effect after restarting Invoklet", layout.Message);
        var buttons = Assert.IsType<StackPanel>(layout.Actions).Children.OfType<Button>().ToArray();
        Assert.Equal("Cancel", Assert.Single(buttons, button => button.IsDefault).Content);
        Assert.Contains(buttons, button => Equals(button.Content, "Approve and update"));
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
