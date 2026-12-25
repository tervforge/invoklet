namespace Invoklet.Sandbox.Linux;

/// <summary>
/// What every sandboxed process on Linux may reach besides its policy, because a dynamically linked program and the
/// .NET runtime do not start without it. Nothing here holds user data. The runtime's own folder is not here: the caller
/// grants it, as it knows which runtime it starts.
/// </summary>
internal static class LinuxBaseProfile
{
    /// <summary>Folders and files that are only read.</summary>
    public static IReadOnlyList<string> Read { get; } =
    [
        "/lib", // Shared libraries on systems without a merged /usr.
        "/lib64", // The same, for 64-bit libraries on some distributions.
        "/usr/lib", // Shared libraries: libc, libstdc++, ICU, OpenSSL; also /usr/lib/locale.
        "/usr/lib64", // The same on distributions that keep 64-bit libraries apart.
        "/usr/share/zoneinfo", // Time zones for TimeZoneInfo.
        "/etc/ld.so.cache", // Where the dynamic loader finds libraries.
        "/etc/localtime", // The local time zone.
        "/dev/urandom", // Randomness for the runtime and System.Random.
        "/dev/random", // The same, for code that asks for it by this name.
        // The runtime reads its own maps, limits and status, the total memory and the processor time. It is all of
        // /proc because a child's /proc/self is another folder than its parent's. Landlock keeps the private parts of
        // processes outside the sandbox (environ, maps, mem, fd) closed, as it refuses ptrace access to them; what is
        // left, such as command lines, every user on the machine can already read.
        "/proc",
        "/sys/fs/cgroup", // The container's memory and processor limits, which the runtime respects.
        "/sys/devices/system/cpu", // Which processors are online, for Environment.ProcessorCount.
    ];

    /// <summary>Added to <see cref="Read"/> when the policy grants the network: what name lookup and TLS read.</summary>
    public static IReadOnlyList<string> NetworkRead { get; } =
    [
        "/etc/resolv.conf", // The DNS servers.
        "/etc/hosts", // Names that resolve without DNS.
        "/etc/nsswitch.conf", // Which name services glibc asks.
        "/etc/host.conf", // glibc's resolver options.
        "/etc/gai.conf", // The order of addresses getaddrinfo returns.
        "/etc/ssl", // Trusted certificates on Debian, Ubuntu and openSUSE.
        "/etc/pki", // Trusted certificates on Fedora and RHEL.
        "/etc/ca-certificates", // Local additions to the trusted certificates.
        "/usr/share/ca-certificates", // The certificates /etc/ssl/certs links to.
    ];

    /// <summary>Files that are read and written.</summary>
    public static IReadOnlyList<string> Write { get; } =
    [
        "/dev/null", // Discarded output, which the runtime and libraries open.
    ];

    /// <summary>The folders searched for the dynamic loader (ld-linux, ld-musl), which runs every program and so needs
    /// the right to execute.</summary>
    public static IReadOnlyList<string> LoaderFolders { get; } = ["/lib", "/lib64", "/usr/lib", "/usr/lib64"];

    /// <summary>Whether <paramref name="fileName"/> is a dynamic loader, such as ld-linux-x86-64.so.2 or
    /// ld-musl-aarch64.so.1.</summary>
    public static bool IsLoader(string fileName) =>
        fileName.StartsWith("ld-", StringComparison.Ordinal) && fileName.Contains(".so", StringComparison.Ordinal);
}
