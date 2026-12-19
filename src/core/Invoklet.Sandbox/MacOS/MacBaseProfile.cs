namespace Invoklet.Sandbox.MacOS;

/// <summary>
/// What every sandboxed process on macOS may reach besides its policy, because a program and the .NET runtime do not
/// start without it. Nothing here holds user data. Paths are real paths, as Seatbelt matches them: <c>/private/var</c>
/// and <c>/private/etc</c>, not <c>/var</c> and <c>/etc</c>. The runtime's own folder is not here: the caller grants it.
/// The Mach services and the rest of the rules are in the launcher's <c>MacOS/SeatbeltProfile.cs</c>.
/// </summary>
internal static class MacBaseProfile
{
    /// <summary>Folders and files that are only read.</summary>
    public static IReadOnlyList<string> Read { get; } =
    [
        "/System/Library", // Frameworks, the dyld shared cache and the system's own data.
        "/System/Cryptexes", // Since macOS 13 the dyld cache and some libraries live in cryptexes.
        "/System/Volumes/Preboot/Cryptexes", // Where those cryptexes are mounted.
        "/usr/lib", // libSystem, libicucore and the other system libraries.
        "/usr/share", // ICU data and time zones (/usr/share/zoneinfo).
        "/private/var/db/timezone", // Where /usr/share/zoneinfo and /etc/localtime point.
        "/private/var/db/dyld", // The dyld shared cache on macOS 10.15 and older.
        "/dev/urandom", // Randomness for the runtime and System.Random.
        "/dev/random", // The same, for code that asks for it by this name.
    ];

    /// <summary>Added to <see cref="Read"/> when the policy grants the network: what name lookup and TLS read.</summary>
    public static IReadOnlyList<string> NetworkRead { get; } =
    [
        "/private/etc/hosts", // Names that resolve without DNS.
        "/private/etc/services", // Port names.
        "/private/etc/resolv.conf", // The DNS servers, for code that reads them itself.
        "/private/var/run/resolv.conf", // Where /etc/resolv.conf points.
        "/private/etc/ssl", // OpenSSL's certificates, for programs that bring their own TLS.
    ];

    /// <summary>Files that are read and written.</summary>
    public static IReadOnlyList<string> Write { get; } =
    [
        "/dev/null", // Discarded output, which the runtime and libraries open.
    ];
}
