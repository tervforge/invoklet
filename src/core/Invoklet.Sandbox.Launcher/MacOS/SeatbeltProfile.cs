using System.Text;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Launcher.MacOS;

/// <summary>
/// Turns a <see cref="LauncherPolicy"/> into a Seatbelt profile for <c>sandbox_init_with_parameters</c>. Everything is
/// denied unless a rule here allows it. Paths never go into the profile's text: each is a parameter, so a quote, a
/// bracket or a semicolon in a path cannot change the profile. Seatbelt matches the real path of a file, so the paths
/// must already be resolved (<c>/private/var</c>, not <c>/var</c>), which the module's policy builder does.
/// </summary>
internal static class SeatbeltProfile
{
    /// <summary>The Mach services every confined process may reach. Each is a system daemon the C library and the .NET
    /// runtime call while they start or run; none of them hands out user files.</summary>
    public static IReadOnlyList<string> BaseServices { get; } =
    [
        "com.apple.system.opendirectoryd.libinfo", // getpwuid and getgrgid: the user's name and home folder.
        "com.apple.system.notification_center", // notify(3), which the C library uses for time zone changes.
        "com.apple.logd", // os_log, where the system libraries write their messages.
        "com.apple.system.logger", // syslog, the older way to the same place.
    ];

    /// <summary>The Mach services added with the network: name lookup and certificate checks for TLS.</summary>
    public static IReadOnlyList<string> NetworkServices { get; } =
    [
        "com.apple.dnssd.service", // mDNSResponder, which answers every name lookup on macOS.
        "com.apple.SystemConfiguration.DNSConfiguration", // Which DNS servers to ask.
        "com.apple.SystemConfiguration.configd", // Network settings and reachability.
        "com.apple.networkd", // The network stack's own daemon, which name lookup asks.
        "com.apple.trustd", // Certificate trust for TLS (SslStream and HttpClient go through Security.framework).
        "com.apple.trustd.agent", // The same, in the user's session.
    ];

    /// <summary>The profile text and its parameters, as alternating names and values.</summary>
    public static (string Profile, IReadOnlyList<string> Parameters) Build(LauncherPolicy policy)
    {
        var text = new StringBuilder();
        var parameters = new List<string>();

        text.AppendLine("(version 1)");
        text.AppendLine("(deny default)");

        // stat, lstat and readlink anywhere: the loader, the runtime and Path.GetFullPath walk paths from the root. It
        // shows that a file exists and its size and dates, never what is in it or what a folder holds.
        text.AppendLine("(allow file-read-metadata)");

        // Listing the root folder itself, and nothing under it: dyld opens "/" while it starts any program, and a
        // program killed there prints nothing. The names in "/" are the same on every Mac.
        text.AppendLine("(allow file-read-data (literal \"/\"))");

        // Reading the granted paths, and mapping code from them: the runtime loads its libraries from a read path.
        Rule(text, parameters, "READ", policy.Read, "(allow file-read* file-map-executable {0})");

        // Listing the working folder, and nothing under it: getcwd, and so Directory.GetCurrentDirectory, opens it.
        Rule(text, parameters, "LIST", policy.List, "(allow file-read-data {0})", "literal");

        // Reading and changing the granted paths.
        Rule(text, parameters, "WRITE", policy.Write, "(allow file-read* file-write* {0})");

        // But no symbolic links: a later run granted a path in a writable folder would get whatever a link there points
        // to. A later rule wins over an earlier one.
        text.AppendLine("(deny file-write-create (vnode-type SYMLINK))");

        // Running the program and the programs the policy names, which also have to be read and mapped.
        Rule(text, parameters, "EXEC", policy.Execute, "(allow process-exec* file-read* file-map-executable {0})");

        if (policy.Processes)
        {
            // Starting other processes, which inherit this profile; and signalling and inspecting them.
            text.AppendLine("(allow process-fork)");
            text.AppendLine("(allow signal (target same-sandbox))");
            text.AppendLine("(allow process-info* (target same-sandbox))");
        }
        else
        {
            // Without processes, only itself: the runtime signals its own threads and reads its own process info.
            text.AppendLine("(allow signal (target self))");
            text.AppendLine("(allow process-info* (target self))");
        }

        // Kernel settings any user can read: processor count, memory size, the OS version; but not the process table,
        // where kern.procargs2 gives the arguments and environment of every process of the user, the host's included.
        text.AppendLine("(allow sysctl-read)");
        text.AppendLine("(deny sysctl-read (sysctl-name-prefix \"kern.proc\"))");

        var services = policy.Network ? BaseServices.Concat(NetworkServices) : BaseServices;
        text.Append("(allow mach-lookup");
        foreach (var service in services)
            text.Append(" (global-name \"").Append(service).Append("\")");
        text.AppendLine(")");

        // The shared memory notify(3) reads its state from.
        text.AppendLine("(allow ipc-posix-shm-read* (ipc-posix-name \"apple.shm.notification_center\"))");

        if (policy.Network)
        {
            // Sockets, IP connections out and in, and the one Unix socket name lookup goes through. Other Unix sockets,
            // such as the Docker socket, stay closed.
            text.AppendLine("(allow system-socket)");
            text.AppendLine("(allow network-outbound (remote ip \"*:*\"))");
            text.AppendLine("(allow network-bind network-inbound (local ip \"*:*\"))");
            text.AppendLine("(allow network-outbound (literal \"/private/var/run/mDNSResponder\"))");
        }

        return (text.ToString(), parameters);
    }

    /// <summary>One rule over a list of paths, each a parameter: <c>(subpath (param "READ_0"))</c> and so on, or
    /// <c>literal</c> for the path itself without what is under it. An empty list writes no rule.</summary>
    private static void Rule(
        StringBuilder text, List<string> parameters, string prefix, IEnumerable<string> paths, string format,
        string filter = "subpath")
    {
        var filters = new StringBuilder();
        var index = 0;
        foreach (var path in paths)
        {
            var name = $"{prefix}_{index++}";
            parameters.Add(name);
            parameters.Add(path);
            filters.Append(" (").Append(filter).Append(" (param \"").Append(name).Append("\"))");
        }
        if (index > 0)
            text.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, format, filters.ToString().TrimStart()));
    }
}
