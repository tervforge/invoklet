using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.MacOS;

/// <summary>The running macOS, asked for the same function the launcher calls.</summary>
internal sealed class MacSystem : IMacSystem
{
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";

    public Architecture Architecture => RuntimeInformation.ProcessArchitecture;

    public bool HasSandboxInit()
    {
        if (!NativeLibrary.TryLoad(LibSystem, out var library))
            return false;
        try
        {
            return NativeLibrary.TryGetExport(library, "sandbox_init_with_parameters", out _);
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }
}
