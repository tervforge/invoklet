namespace Invoklet.Sandbox.Windows;

/// <summary>The AppContainer capabilities a policy grants. Without any, an AppContainer process has no network at all,
/// loopback included.</summary>
internal static class WindowsCapabilities
{
    /// <summary>internetClient: outgoing connections to the internet.</summary>
    public const string InternetClient = "S-1-15-3-1";

    /// <summary>internetClientServer: incoming connections from the internet as well.</summary>
    public const string InternetClientServer = "S-1-15-3-2";

    /// <summary>privateNetworkClientServer: the home or work network, both directions.</summary>
    public const string PrivateNetworkClientServer = "S-1-15-3-3";

    public static IReadOnlyList<string> For(SandboxPolicy policy) =>
        policy.Network == NetworkAccess.All
            ? [InternetClient, InternetClientServer, PrivateNetworkClientServer]
            : [];
}
