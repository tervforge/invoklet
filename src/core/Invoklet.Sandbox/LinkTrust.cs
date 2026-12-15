using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Invoklet.Sandbox;

/// <summary>
/// Decides whether a link found in a sandbox path may be followed. A sandboxed run may create links in the folders it
/// can write, and a later run granted such a path would get whatever the link points to, so a link is followed only
/// in a folder that only root can change: owned by root and writable by neither its group nor others. That keeps the
/// system's own links (<c>/var</c> on macOS, <c>/lib</c> on merged-usr Linux) and refuses the user's.
/// </summary>
/// <remarks>Windows does not let an AppContainer create a symbolic link, nor a junction to a folder it may not write,
/// so there every link is followed. A process run as root can change any folder, so for root this only keeps out links
/// in folders open to other users.</remarks>
internal static partial class LinkTrust
{
    private const int AtCurrentFolder = -100;
    private const uint StatxUid = 0x8;
    private const int StatxUidOffset = 20;
    private const int MacUidOffset = 16;

    public static bool OnlyRootCanChange(string folder)
    {
        if (OperatingSystem.IsWindows())
            return true;
        try
        {
            if ((File.GetUnixFileMode(folder) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
                return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        return OwnerOf(folder) == 0;
    }

    private static uint? OwnerOf(string folder)
    {
        Span<byte> buffer = stackalloc byte[256];
        if (OperatingSystem.IsLinux())
        {
            return Statx(AtCurrentFolder, folder, 0, StatxUid, buffer) == 0
                ? BinaryPrimitives.ReadUInt32LittleEndian(buffer[StatxUidOffset..])
                : null;
        }
        if (OperatingSystem.IsMacOS())
        {
            var result = RuntimeInformation.ProcessArchitecture == Architecture.X64
                ? MacStatX64(folder, buffer)
                : MacStat(folder, buffer);
            return result == 0 ? BinaryPrimitives.ReadUInt32LittleEndian(buffer[MacUidOffset..]) : null;
        }
        return null;
    }

    [LibraryImport("libc", EntryPoint = "statx", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Statx(int folder, string path, int flags, uint mask, Span<byte> buffer);

    // The 64-bit inode form, which arm64 has under the plain name and x64 under its own.
    [LibraryImport("libc", EntryPoint = "stat", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int MacStat(string path, Span<byte> buffer);

    [LibraryImport("libc", EntryPoint = "stat$INODE64", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int MacStatX64(string path, Span<byte> buffer);
}
