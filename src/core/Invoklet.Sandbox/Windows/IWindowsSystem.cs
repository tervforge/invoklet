namespace Invoklet.Sandbox.Windows;

/// <summary>What the Windows sandbox asks of the running Windows before it starts anything.</summary>
internal interface IWindowsSystem
{
    /// <summary>The Windows build number, such as 17763 for Windows 10 1809.</summary>
    int BuildNumber { get; }

    /// <summary>Whether userenv.dll exports CreateAppContainerProfile, which the sandbox makes its AppContainer with.</summary>
    bool HasAppContainerProfiles();
}
