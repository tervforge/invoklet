namespace Invoklet.Sandbox.Windows;

/// <summary>How much of a file or folder an AppContainer gets.</summary>
internal enum WindowsAccess
{
    /// <summary>Only passing through a folder, so that it can be the working folder; its contents stay closed.</summary>
    Traverse,

    /// <summary>Reading and running a file, or everything under a folder.</summary>
    ReadExecute,

    /// <summary>Reading, writing, creating and deleting, for a file or everything under a folder.</summary>
    Modify,
}

/// <summary>One entry the sandbox adds to a file's or folder's access list for the AppContainer.</summary>
internal sealed record WindowsGrant(string Path, WindowsAccess Access);

/// <summary>Turns a policy into the access the AppContainer needs on the file system.</summary>
internal static class WindowsGrants
{
    /// <param name="policy">What the caller granted.</param>
    /// <param name="program">The full path of the program to start, which may always run.</param>
    /// <param name="workingDirectory">The working folder, which the process may pass through.</param>
    /// <param name="temporaryFolder">The run's own folder for TEMP and TMP, which the process may write.</param>
    public static IReadOnlyList<WindowsGrant> For(
        SandboxPolicy policy, string program, string workingDirectory, string temporaryFolder)
    {
        var grants = new List<WindowsGrant> { new(program, WindowsAccess.ReadExecute) };
        grants.AddRange(policy.ReadPaths.Select(path => new WindowsGrant(path, WindowsAccess.ReadExecute)));
        grants.AddRange(policy.WritePaths.Select(path => new WindowsGrant(path, WindowsAccess.Modify)));
        grants.Add(new WindowsGrant(temporaryFolder, WindowsAccess.Modify));
        grants.Add(new WindowsGrant(workingDirectory, WindowsAccess.Traverse));

        // One entry per path, with the most access any grant gives it.
        return [.. grants
            .GroupBy(grant => grant.Path, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.MaxBy(grant => grant.Access)!)];
    }
}
