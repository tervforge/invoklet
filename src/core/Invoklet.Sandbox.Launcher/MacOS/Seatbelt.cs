using System.Runtime.InteropServices;
using Invoklet.Sandbox.Launching;

namespace Invoklet.Sandbox.Launcher.MacOS;

/// <summary>
/// Applies the Seatbelt profile to the launcher's own process with <c>sandbox_init_with_parameters</c>, the call
/// <c>sandbox-exec</c> and Chromium use. Once applied it cannot be lifted, and every process started later inherits it.
/// </summary>
internal static unsafe partial class Seatbelt
{
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";

    public static void Apply(LauncherPolicy policy)
    {
        var (profile, parameters) = SeatbeltProfile.Build(policy);
        var strings = new List<nint>();
        try
        {
            var profileText = Marshal.StringToCoTaskMemUTF8(profile);
            strings.Add(profileText);
            var vector = new nint[parameters.Count + 1];
            for (int i = 0; i < parameters.Count; i++)
            {
                vector[i] = Marshal.StringToCoTaskMemUTF8(parameters[i]);
                strings.Add(vector[i]);
            }

            byte* error = null;
            int result;
            fixed (nint* pointer = vector)
                result = SandboxInitWithParameters((byte*)profileText, 0, pointer, &error);
            if (result != 0)
            {
                var message = error is null ? "no reason given" : Marshal.PtrToStringUTF8((nint)error);
                if (error is not null)
                    SandboxFreeError(error);
                throw new LauncherException($"sandbox_init refused the profile: {message}");
            }
        }
        finally
        {
            foreach (var item in strings)
                Marshal.FreeCoTaskMem(item);
        }
    }

    [LibraryImport(LibSystem, EntryPoint = "sandbox_init_with_parameters")]
    private static partial int SandboxInitWithParameters(byte* profile, ulong flags, nint* parameters, byte** error);

    [LibraryImport(LibSystem, EntryPoint = "sandbox_free_error")]
    private static partial void SandboxFreeError(byte* error);
}
