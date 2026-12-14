using System.Runtime.InteropServices;

namespace Invoklet.Sandbox.MacOS;

/// <summary>What the macOS sandbox asks the system before a start; an interface so tests can play other systems.</summary>
internal interface IMacSystem
{
    /// <summary>The architecture of this process.</summary>
    Architecture Architecture { get; }

    /// <summary>Whether the system still has <c>sandbox_init_with_parameters</c>, which the launcher calls.</summary>
    bool HasSandboxInit();
}
