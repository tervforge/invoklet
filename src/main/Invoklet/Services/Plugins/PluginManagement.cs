using Invoklet.BuiltIns;
using Invoklet.Plugins.Hosting;

namespace Invoklet.Services.Plugins;

internal static class PluginManagement
{
    /// <summary>
    /// The NuGet feed the Plugins page offers packages from: the anonymous static feed the plugins repository deploys to GitHub
    /// Pages, because GitHub Packages asks for a token even for public packages.
    /// </summary>
    public const string DefaultPluginFeed = "https://tervforge.github.io/invoklet-plugins/v3/index.json";

    /// <summary>Points the Plugins page at another NuGet v3 feed, such as a local test feed.</summary>
    public const string PluginFeedVariable = "INVOKLET_PLUGIN_FEED";

    public static PluginFeedResolver CreatePluginFeed() =>
        new(new NuGetPluginFeed(Environment.GetEnvironmentVariable(PluginFeedVariable) is { Length: > 0 } feed ? feed : DefaultPluginFeed),
            PluginStartup.ApplicationVersion, PluginStartup.ReadBundledCatalog());

    public static PluginPackageInstaller CreatePluginInstaller() =>
        new(PluginStartup.UserPluginDirectory, PluginStartup.InventoryStore, PluginStartup.ReadBundledCatalog(), PluginStartup.ApplicationVersion);
}
