using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Invoklet.Avalonia.Themes;
using Invoklet.BuiltIns;
using Invoklet.Contracts;
using Invoklet.Contracts.Connections;
using Invoklet.Languages.CSharp;
using Invoklet.Languages.DotnetCommon;
using Invoklet.Languages.DotnetCommon.Sdk;
using Invoklet.Logging;
using Invoklet.Plugins.Hosting;
using Invoklet.Secrets;
using Invoklet.Services;
using Invoklet.Services.BuildCache;
using Invoklet.Services.Connections;
using Invoklet.Services.Desktop;
using Invoklet.Services.Plugins;
using Invoklet.Services.Preferences;
using Invoklet.Services.Recovery;
using Invoklet.Services.Scaling;
using Invoklet.Services.Secrets;
using Invoklet.Services.Setup;
using Invoklet.Services.Tabs;
using Invoklet.Services.Updates;
using Invoklet.UserControls;
using Invoklet.UserControls.Models;
using Invoklet.Windows;
using Invoklet.Windows.Healpers;
using Invoklet.Windows.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TervForge.HtmlRenderer.Avalonia;
using Windows_AboutWindow = Invoklet.Windows.AboutWindow;
using Windows_ConnectionsWindow = Invoklet.Windows.ConnectionsWindow;
using Windows_DependenciesWindow = Invoklet.Windows.DependenciesWindow;
using Windows_MainWindow = Invoklet.Windows.MainWindow;
using Windows_PathStoreWindow = Invoklet.Windows.PathStoreWindow;
using Windows_PreferencesWindow = Invoklet.Windows.PreferencesWindow;
using Windows_SecretStoreWindow = Invoklet.Windows.SecretStoreWindow;
using Windows_SetupWizardWindow = Invoklet.Windows.SetupWizardWindow;
using Windows_SplashWindow = Invoklet.Windows.SplashWindow;

namespace Invoklet;

public class App : Application
{
    // How long a script's build-cache directory can sit unused before PruneStale reclaims it
    //.
    private static readonly TimeSpan BuildCacheMaxAge = TimeSpan.FromDays(14);

    // How long a connection's cached schema (a gRPC server's services, for instance) can sit
    // unread before PruneStale reclaims it, so %APPDATA%/Invoklet/connection-schemas doesn't grow
    // unbounded with files left behind by removed, renamed or changed connections.
    private static readonly TimeSpan ConnectionSchemaCacheMaxAge = TimeSpan.FromDays(30);

    private ServiceProvider? _serviceProvider;

    public override void Initialize()
    {
        AvaloniaRendererComposition.Configure();
        AvaloniaXamlLoader.Load(this);

        // Avalonia.Native creates its application-menu
        // exporter in an AppBuilder.AfterSetup callback, i.e. right after this method returns and
        // before OnFrameworkInitializationCompleted. If Application has no NativeMenu by then, the
        // exporter installs its own default app menu (the "About Avalonia" item) and doesn't pick up
        // a menu assigned later. Setting it here — before any window, including SetupWizardWindow —
        // is the earliest point the Application exists. Other platforms ignore Application menus.
        NativeMenu.SetMenu(this, CreateApplicationMenu());
    }

    // Deliberately empty: every command lives in MainWindow's menu, so each OS has the same
    // File/Edit/…/Help paths (About under Help, Exit under File). Program.BuildAvaloniaApp turns off
    // the items macOS would otherwise append (Services, Hide, Show All, Quit).
    internal static NativeMenu CreateApplicationMenu() => new();

    public override void OnFrameworkInitializationCompleted()
    {
        // App-wide setup of this OS's desktop integration (macOS's Control-click, Linux's UI font, …).
        DesktopIntegration.Current.OnApplicationStarted(this);
        WindowChrome.Install(this, DesktopIntegration.Current);
        var args = (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Args ?? [];
        string? pluginArgumentError = null;
        PluginDevelopmentOptions plugins;
        try { plugins = PluginStartup.ParseArguments(args); }
        catch (ArgumentException ex)
        {
            pluginArgumentError = ex.Message;
            plugins = new PluginDevelopmentOptions(null, args);
        }
        var serviceProvider = ConfigureServices(plugins, pluginArgumentError);
        _serviceProvider = serviceProvider;

        // Preferences → Logging takes effect at once.
        var preferences = serviceProvider.GetRequiredService<IPreferencesService>();
        var logSwitch = serviceProvider.GetRequiredService<LogLevelSwitch>();
        preferences.Changed += () => logSwitch.Apply(preferences.Logging.Level);

        ILogger logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger<App>();
        if (pluginArgumentError is not null) logger.LogWarning("{PluginArgumentError}", pluginArgumentError);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            logger.LogCritical(e.ExceptionObject as Exception, "Unhandled exception (IsTerminating: {IsTerminating})", e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            logger.LogError(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            RequestedThemeVariant = PreferencesService.ReadForStartup().Appearance.Mode switch
            {
                ThemeMode.Light => BuiltInInterfaceThemes.GetVariant("invoklet.theme.warm-light"),
                ThemeMode.Dark => BuiltInInterfaceThemes.GetVariant("invoklet.theme.midnight"),
                _ => PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Light
                    ? BuiltInInterfaceThemes.GetVariant("invoklet.theme.warm-light")
                    : BuiltInInterfaceThemes.GetVariant("invoklet.theme.midnight"),
            };

            // Before any window exists, so each one is first laid out at the interface scale.
            var viewScale = ViewScale.For(serviceProvider.GetRequiredService<IPreferencesService>());
            InterfaceScaling.Attach(viewScale);

            var splash = new Windows_SplashWindow();
            desktop.MainWindow = splash;

            ApplicationExit.Attach(() => desktop.MainWindow, serviceProvider.GetRequiredService<IPreferencesService>(), desktop);
            var restart = serviceProvider.GetRequiredService<ApplicationRestart>();
            desktop.Exit += (_, _) =>
            {
                viewScale.Flush();
                // The recovery store releases its session lock when the provider is disposed.
                serviceProvider.Dispose();
                restart.StartReplacementAfterExit();
            };

            base.OnFrameworkInitializationCompleted();

            // Let Avalonia open and render the splash before checking installed tools or creating
            // the editor window. The prerequisite check can start a dotnet process on first launch.
            Dispatcher.UIThread.Post(() => _ = StartDesktopAsync(desktop, splash,
                () =>
                {
                    var prerequisites = serviceProvider.GetRequiredService<IPrerequisiteService>();
                    return Task.Run(() =>
                    {
                        serviceProvider.GetRequiredService<PluginSession>();
                        return prerequisites.Check().IsComplete;
                    });
                },
                complete => CreateStartupWindow(complete, desktop, serviceProvider, logger), logger), DispatcherPriority.Background);
            return;
        }

        base.OnFrameworkInitializationCompleted();
    }

    internal static async Task StartDesktopAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        Windows_SplashWindow splash,
        Func<Task<bool>> checkPrerequisites,
        Func<bool, Window> createWindow,
        ILogger logger,
        TimeSpan? readyTimeout = null)
    {
        if (splash.HasClosed) return;
        try
        {
            splash.SetStartupStatus("Checking .NET SDK and debugger…");
            var complete = await checkPrerequisites();
            if (splash.HasClosed) return;
            ShowStartupWindow(createWindow(complete), desktop, readyTimeout);
        }
        catch (Exception ex)
        {
            if (splash.HasClosed) return;
            desktop.MainWindow = splash;
            logger.LogCritical(ex, "Invoklet startup failed");
            splash.ShowStartupError();
        }
    }

    private static Window CreateStartupWindow(bool complete,
        IClassicDesktopStyleApplicationLifetime desktop, ServiceProvider services, ILogger logger)
    {
        // The startup plugin snapshot is ready before the workspace or setup wizard needs its palette.
        services.GetRequiredService<IThemeService>();
        if (complete) return CreateMainWindow();

        var wizard = services.GetRequiredService<Windows_SetupWizardWindow>();
        wizard.Continued += () =>
        {
            try { ShowStartupWindow(CreateMainWindow(), desktop); }
            catch (Exception ex)
            {
                // The same error window as a failure before the wizard, instead of a wizard that seems to do nothing.
                logger.LogCritical(ex, "Opening the workspace after setup failed");
                var error = new Windows_SplashWindow();
                desktop.MainWindow = error;
                error.Show();
                error.ShowStartupError();
                wizard.Close();
            }
        };
        return wizard;

        Windows_MainWindow CreateMainWindow()
        {
            var window = services.GetRequiredService<Windows_MainWindow>();
            if (services.GetRequiredService<PluginDevelopmentOptions>().Directory is not null)
                window.ShowPluginDevelopmentWarning();
            return window;
        }
    }

    internal static void ShowStartupWindow(Window window, IClassicDesktopStyleApplicationLifetime desktop,
        TimeSpan? readyTimeout = null)
    {
        var previous = desktop.MainWindow;
        desktop.MainWindow = window;
        var targetOpacity = window.Opacity;
        // Construct and lay out the destination while it remains invisible. This prevents a
        // partially initialized editor (empty tabs, unstyled controls, or placeholder panes)
        // from flashing between the splash screen and the ready workspace.
        window.Opacity = 0;
        try { window.Show(); }
        catch
        {
            window.Opacity = targetOpacity;
            desktop.MainWindow = previous;
            if (window.IsVisible) window.Close();
            throw;
        }
        _ = RevealStartupWindowAsync(window, desktop, previous, targetOpacity, readyTimeout ?? DefaultStartupReadyTimeout);
    }

    // At most this long behind the splash, so a stuck tab can't keep Invoklet from showing at all.
    internal static readonly TimeSpan DefaultStartupReadyTimeout = TimeSpan.FromSeconds(30);

    private static async Task RevealStartupWindowAsync(Window window,
        IClassicDesktopStyleApplicationLifetime desktop, Window? previous, double targetOpacity, TimeSpan readyTimeout)
    {
        if (window is IStartupWindow startup)
        {
            // One limit for all the steps together.
            var deadline = Task.Delay(readyTimeout);
            foreach (var step in startup.StartupSteps)
            {
                if (step.Done.IsCompleted) continue;
                (previous as Windows_SplashWindow)?.SetStartupStatus(step.Status);
                if (await Task.WhenAny(step.Done, deadline) == deadline) break;
            }
        }
        // Give the destination two frames: one for the initial layout and one for bindings and
        // deferred control initialization. Only then reveal it and close the previous window.
        Dispatcher.UIThread.Post(() =>
        {
            if (!window.IsVisible || !ReferenceEquals(desktop.MainWindow, window)) return;
            window.UpdateLayout();
            Dispatcher.UIThread.Post(() =>
            {
                if (!window.IsVisible || !ReferenceEquals(desktop.MainWindow, window)) return;
                window.Opacity = targetOpacity;
                previous?.Close();
            }, DispatcherPriority.Render);
        }, DispatcherPriority.Background);
    }

    private ServiceProvider ConfigureServices(PluginDevelopmentOptions plugins, string? pluginArgumentError)
    {
        var services = new ServiceCollection();
        services.AddSingleton(plugins);
        services.AddSingleton<ThemeCatalog>();
        services.AddSingleton<IThemeCatalog>(sp => sp.GetRequiredService<ThemeCatalog>());
        services.AddSingleton(sp => PluginStartup.Load(plugins.Directory, sp.GetRequiredService<ILoggerFactory>(),
            [new ConnectionPluginRoleHandler(sp.GetRequiredService<ConnectionDriverRegistry>()), sp.GetRequiredService<ThemeCatalog>()]));
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            services.AddSingleton(desktop);
            services.AddSingleton<ApplicationRestart>();
        }

        services.AddSingleton<Application>(this);
        services.AddSingleton<IPreferencesService, PreferencesService>();
        services.AddSingleton(DesktopIntegration.Current);
        services.AddSingleton<IThemeService>(sp =>
        {
            _ = sp.GetRequiredService<PluginSession>();
            var catalog = sp.GetRequiredService<IThemeCatalog>();
            return new ThemeService(this, sp.GetRequiredService<IPreferencesService>(), catalog.Interfaces, catalog.Editors);
        });
        services.AddSingleton<IFileSystemService, FileSystemService>();
        services.AddSingleton<ISdkProvider, DotnetSdkProvider>();
        services.AddSingleton<IRuntimeReferenceLocator, DotnetRuntimeReferenceLocator>();
        services.AddSingleton<INuGetSourceStore, InvokletNuGetConfigStore>();
        services.AddSingleton<IPackageSearchService, NuGetPackageSearchService>();
        services.AddSingleton<ILocalPackageCacheService, LocalPackageCacheService>();
        services.AddSingleton<IWindowService, WindowService>();
        // The first time a script asks for a secret, the user is asked whether it may.
        services.AddSingleton(sp =>
        {
            // The window service is taken when a question is asked, on the UI thread: the gate itself may be built on another (the
            // language registry is warmed up in the background), and the theme behind the window service must not be.
            var gate = new SecretAccessGate(sp.GetRequiredService<IPreferencesService>(),
                (script, secret, isSave, stopped) => sp.GetRequiredService<IWindowService>().ConfirmSecretAccessAsync(script, secret, isSave, stopped),
                confirmChange: (script, secret, remove, stopped) => sp.GetRequiredService<IWindowService>().ConfirmSecretChangeAsync(script, secret, remove, stopped));
            // Invoklet's own saves keep an allowed script allowed; another program's change is asked about again.
            ScriptFileWrites.Written += gate.ScriptWritten;
            return gate;
        });
        services.AddSingleton<IBuildCacheService, BuildCacheService>();
        services.AddSingleton<IResidencyPolicy, RecentTabsResidencyPolicy>();
        // Released tab content waits in the session folder of the recovery store, which owns it.
        services.AddSingleton<ITabSpillStore>(sp =>
        {
            return new SessionSpillStore(sp.GetRequiredService<DiskRecoveryStore>());
        });
        services.AddSingleton<TabLifecycleManager>();
        services.AddSingleton<IPrerequisiteService, PrerequisiteService>();
        services.AddSingleton<ISetupDownloader, SetupDownloader>();
        services.AddSingleton<IReleaseMetadataReader, ReleaseMetadataReader>();
        services.AddSingleton<IUpdateCheckService, UpdateCheckService>();
        services.AddSingleton<ISetupProcessRunner, SetupProcessRunner>();
        services.AddSingleton<ISetupInstallerService, SetupInstallerService>();

        AddLogging(services);

        services.AddSingleton<ILanguageHostRegistry>(sp =>
        {
            ILoggerFactory loggerFactory = sp.GetRequiredService<ILoggerFactory>();
            // A secret a script asked the user for (Util.GetSecret) is kept in the Secret Store.
            var secrets = sp.GetRequiredService<ISecretStore>();
            var paths = sp.GetRequiredService<IPathStore>();
            var gate = sp.GetRequiredService<SecretAccessGate>();
            var writer = new ScriptSecretWriter(secrets, gate.MayAccessOnUiThreadAsync, gate.SecretCreatedOnUiThreadAsync);
            // A script asks for the value of a secret and gets only that: the store's key stays here. The keychain, which may ask the user
            // to unlock it, is opened only then, and a store still in plain text is encrypted at that point.
            LanguageHostRegistry registry = new()
            {
                ScriptSecretSaver = writer.SaveAsync,
                SecretAccessApprover = gate.MayAccessOnUiThreadAsync,
                SecretReader = name =>
                {
                    (secrets as FileSecretStore)?.EncryptIfPlain();
                    return secrets.Read(name);
                },
                // Util.GetPath: the script gets the one path it names, never the store.
                PathReader = paths.Read,
            };
            var runtimeReferences = sp.GetRequiredService<IRuntimeReferenceLocator>();
            BuiltInCatalog.RegisterLanguages(registry, loggerFactory, runtimeReferences);
            return registry;
        });

        services.AddTransient<Windows_MainWindow>();
        services.AddTransient<Windows_AboutWindow>();
        services.AddSingleton(_ => new DiskRecoveryStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Invoklet", "recovery", "v1")));
        services.AddSingleton<IRecoveryStore>(sp => sp.GetRequiredService<DiskRecoveryStore>());
        services.AddSingleton<ISessionSnapshotLoader, DiskSessionSnapshotLoader>();
        services.AddTransient<ISessionRecoveryCoordinator, SessionRecoveryCoordinator>();
        services.AddSingleton<IDiskOperations, DiskOperations>();
        services.AddTransient<MainWindowViewModel>();
        // A rejected --plugins-dev is told on the Plugins page too, not only in the log: the window started without the mode.
        services.AddTransient(sp => new PluginsPageViewModel(sp.GetRequiredService<PluginSession>(), PluginStartup.ReadUserInventory,
            () => sp.GetService<ApplicationRestart>()?.RequestAsync() ?? Task.CompletedTask,
            pluginArgumentError is null ? null : "Plugin development mode could not be enabled. Check --plugins-dev or INVOKLET_PLUGINS_DEV.",
            Directory.Exists, (id, enabled) => PluginStartup.SetPluginEnabled(id, enabled, sp.GetRequiredService<PluginSession>()),
            PluginManagement.CreatePluginInstaller, PluginManagement.CreatePluginFeed));
        services.AddTransient<PreferencesWindowViewModel>();
        services.AddTransient<DependenciesWindowViewModel>();
        services.AddTransient<Windows_PreferencesWindow>();
        services.AddTransient<Windows_DependenciesWindow>();
        services.AddSingleton<ISecretStore>(_ => new FileSecretStore());
        services.AddSingleton<IPathStore>(_ => new FilePathStore());
        services.AddTransient<SecretStoreWindowViewModel>();
        services.AddTransient<Windows_SecretStoreWindow>();
        services.AddTransient<PathStoreWindowViewModel>();
        services.AddTransient<Windows_PathStoreWindow>();
        services.AddSingleton(_ => BuiltInCatalog.CreateConnectionDrivers());
        // What some drivers read from the endpoint before a build (a gRPC server's services), kept
        // on disk; secrets for reading it come from the Secret Store.
        services.AddSingleton(sp => new ConnectionSchemas(sp.GetRequiredService<ConnectionDriverRegistry>(),
            ConnectionSchemaCache.DefaultFolder, DotnetConnectionTools.Default, sp.GetRequiredService<ISecretStore>().Find,
            sp.GetRequiredService<SecretAccessGate>().MayAccessOnUiThreadAsync));
        services.AddSingleton<IConnectionStore>(_ => new FileConnectionStore());
        services.AddSingleton<IConnectionGroupingStore>(sp => new FileConnectionGroupingStore(sp.GetRequiredService<IConnectionStore>().FilePath));
        // Navigation rows and attached/collapsed state belong to one main-window session.
        services.AddTransient(sp => new ConnectionNavigationViewModel(
            sp.GetRequiredService<IConnectionStore>(), sp.GetRequiredService<ConnectionDriverRegistry>(),
            sp.GetRequiredService<IConnectionGroupingStore>(), sp.GetRequiredService<ISecretStore>(), sp.GetRequiredService<ConnectionSchemas>()));
        services.AddTransient<ConnectionsWindowViewModel>();
        services.AddTransient<Windows_ConnectionsWindow>();
        services.AddTransient<SetupWizardViewModel>();
        services.AddTransient<Windows_SetupWizardWindow>();
        // The control owns tab controls and subscriptions; it must follow MainWindow's lifetime.
        services.AddTransient<EditorTabsControl>();

        // WindowService's own Func<TWindow> factories (a fresh Transient instance
        // each time a dialog is shown).
        services.AddSingleton<Func<Windows_DependenciesWindow>>(sp => () => sp.GetRequiredService<Windows_DependenciesWindow>());
        services.AddSingleton<Func<Windows_PreferencesWindow>>(sp => () => sp.GetRequiredService<Windows_PreferencesWindow>());
        services.AddSingleton<Func<Windows_SecretStoreWindow>>(sp => () => sp.GetRequiredService<Windows_SecretStoreWindow>());
        services.AddSingleton<Func<Windows_PathStoreWindow>>(sp => () => sp.GetRequiredService<Windows_PathStoreWindow>());
        services.AddSingleton<Func<Windows_ConnectionsWindow>>(sp => () =>
        {
            var window = sp.GetRequiredService<Windows_ConnectionsWindow>();
            var windows = sp.GetRequiredService<IWindowService>();
            window.OpenSource = (text, line, title) => windows.ShowDefinitionInAssemblyExplorerAsync(new DecompiledMemberResult(text, line, title), null);
            return window;
        });
        services.AddSingleton<Func<Windows_AboutWindow>>(sp => () => sp.GetRequiredService<Windows_AboutWindow>());

        var provider = services.BuildServiceProvider();

        // ToDo: split this out into a dedicated app warmup service
        // Each language prepares its editor services in the background so the first tab's completion is fast.
        _ = Task.Run(() => provider.GetRequiredService<ILanguageHostRegistry>().WarmUpIntelliSense());

        // Reclaim build-cache directories for files that haven't been run in a while, so
        // %TEMP%\Invoklet doesn't grow unbounded now that directories persist across restarts.
        _ = Task.Run(() => provider.GetRequiredService<IBuildCacheService>().PruneStale(BuildCacheMaxAge));

        // Reclaim connection schema files left behind by connections removed, renamed or changed
        // since they were last read.
        _ = Task.Run(() => provider.GetRequiredService<ConnectionSchemas>().Cache.PruneStale(ConnectionSchemaCacheMaxAge));

        return provider;
    }

    // The level is read from the settings file before anything is logged and then followed while Invoklet runs; see LogLevelSwitch.
    private static readonly LogLevelSwitch LogSwitch = new(PreferencesService.ReadForStartup().Logging.Level);

    private static void AddLogging(ServiceCollection services)
    {
        var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Invoklet", "logs");
        services.AddLogging(lb => AppLogging.Configure(lb, LogSwitch, new FileLoggerProvider(logDir)));
        services.AddSingleton(LogSwitch);
    }
}
