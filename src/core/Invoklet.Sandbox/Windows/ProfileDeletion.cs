namespace Invoklet.Sandbox.Windows;

/// <summary>
/// What DeleteAppContainerProfile's result says about the profile. Kept apart from <see cref="AppContainerProfile"/>
/// so that the rule runs on every system.
/// </summary>
internal static class ProfileDeletion
{
    private const int ErrorFileNotFound = unchecked((int)0x80070002);
    private const int ErrorPathNotFound = unchecked((int)0x80070003);
    private const int ErrorNotFound = unchecked((int)0x80070490);

    /// <summary>True when the profile is gone: deleted now, or not there to begin with. Any other result means it may
    /// still exist, so the run's journal must stay for a later sweep.</summary>
    public static bool IsGone(int result) =>
        result >= 0 || result is ErrorFileNotFound or ErrorPathNotFound or ErrorNotFound;
}
