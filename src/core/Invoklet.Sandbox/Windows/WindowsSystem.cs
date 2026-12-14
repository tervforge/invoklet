using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.Windows;

/// <summary>The running Windows.</summary>
internal sealed class WindowsSystem : IWindowsSystem
{
    public int BuildNumber => Environment.OSVersion.Version.Build;

    public bool HasAppContainerProfiles()
    {
        if (!NativeLibrary.TryLoad("userenv.dll", out var library))
            return false;
        try
        {
            return NativeLibrary.TryGetExport(library, "CreateAppContainerProfile", out _);
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }
}
