using System.Runtime.Versioning;
using System.Security.Principal;

namespace Invoklet.Sandbox.Windows;

/// <summary>
/// The AppContainer capabilities a policy grants. The sandbox runs as a less privileged AppContainer, which does not get
/// what Windows gives every AppContainer; so without a capability it has no network at all, loopback included, and it
/// reads the registry only through registryRead, which every run gets.
/// </summary>
internal static unsafe class WindowsCapabilities
{
    /// <summary>internetClient: outgoing connections to the internet.</summary>
    public const string InternetClient = "S-1-15-3-1";

    /// <summary>internetClientServer: incoming connections from the internet as well.</summary>
    public const string InternetClientServer = "S-1-15-3-2";

    /// <summary>privateNetworkClientServer: the home or work network, both directions.</summary>
    public const string PrivateNetworkClientServer = "S-1-15-3-3";

    /// <summary>registryRead: the parts of the registry every program reads, such as time zones. Windows derives its
    /// SID from the name; null when this Windows cannot, and anywhere else.</summary>
    public static string? RegistryRead => registryRead.Value;

    private static readonly Lazy<string?> registryRead =
        new(() => OperatingSystem.IsWindows() ? Derive("registryRead") : null);

    public static IReadOnlyList<string> For(SandboxPolicy policy)
    {
        var capabilities = new List<string>();
        if (RegistryRead is { } registry)
            capabilities.Add(registry);
        if (policy.Network == NetworkAccess.All)
            capabilities.AddRange([InternetClient, InternetClientServer, PrivateNetworkClientServer]);
        return capabilities;
    }

    [SupportedOSPlatform("windows")]
    private static string? Derive(string name)
    {
        nint* groups = null;
        nint* sids = null;
        uint groupCount = 0;
        uint sidCount = 0;
        try
        {
            if (!NativeMethods.DeriveCapabilitySidsFromName(name, &groups, &groupCount, &sids, &sidCount) || sidCount == 0)
                return null;
            return new SecurityIdentifier(sids[0]).Value;
        }
        catch (EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            Free(groups, groupCount);
            Free(sids, sidCount);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void Free(nint* list, uint count)
    {
        if (list == null)
            return;
        for (var i = 0; i < count; i++)
            NativeMethods.LocalFree(list[i]);
        NativeMethods.LocalFree((nint)list);
    }
}
