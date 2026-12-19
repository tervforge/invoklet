namespace Invoklet.Sandbox.Launcher.Linux;

/// <summary>
/// Takes every capability from the process before it is confined. Run as root, a program would otherwise keep powers
/// Landlock and seccomp do not cover; and since execve gives root every capability in the bounding set, that set is
/// emptied too, so the program and what it starts get none back. A process without capabilities is left as it is:
/// no_new_privs already keeps it from gaining any.
/// </summary>
internal static class Capabilities
{
    /// <summary>The highest capability number the kernels of today know, used when the kernel does not say.</summary>
    private const int DefaultLastCapability = 40;

    public static void DropAll()
    {
        var header = new LibC.CapabilityHeader { Version = LibC.CapabilityVersion3 };
        Span<LibC.CapabilityData> data = stackalloc LibC.CapabilityData[2];
        if (LibC.CapGet(ref header, data) < 0)
            throw new LauncherException($"Could not read the process's capabilities: {LibC.LastError()}");
        var holdsAny = false;
        foreach (var item in data)
            holdsAny |= (item.Effective | item.Permitted | item.Inheritable) != 0;
        if (!holdsAny && !Environment.IsPrivilegedProcess)
            return;

        for (var capability = 0; capability <= LastCapability(); capability++)
        {
            if (LibC.Prctl(LibC.PrCapbsetRead, (nuint)capability, 0, 0, 0) <= 0)
                continue;
            if (LibC.Prctl(LibC.PrCapbsetDrop, (nuint)capability, 0, 0, 0) < 0)
                throw new LauncherException($"Could not drop capability {capability}: {LibC.LastError()}");
        }
        // Emptying the permitted set ends ambient capabilities too; clearing them first does not depend on that.
        _ = LibC.Prctl(LibC.PrCapAmbient, LibC.PrCapAmbientClearAll, 0, 0, 0);
        data.Clear();
        header = new LibC.CapabilityHeader { Version = LibC.CapabilityVersion3 };
        if (LibC.CapSet(ref header, data) < 0)
            throw new LauncherException($"Could not drop the process's capabilities: {LibC.LastError()}");
    }


    private static int LastCapability()
    {
        try
        {
            return int.Parse(File.ReadAllText("/proc/sys/kernel/cap_last_cap").Trim(),
                System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException)
        {
            return DefaultLastCapability;
        }
    }
}
