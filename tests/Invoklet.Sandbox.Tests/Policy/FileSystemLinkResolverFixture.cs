using Xunit;

namespace Invoklet.Sandbox.Tests.Policy;

/// <summary>A fresh temporary folder, with its links resolved so expectations compare like for like, removed on
/// dispose.</summary>
internal sealed class FileSystemLinkResolverFixture : IDisposable
{
    public FileSystemLinkResolverFixture()
    {
        var created = Directory.CreateTempSubdirectory("invoklet-sandbox-links-").FullName;
        // The temporary folder itself may sit behind a link (/var -> /private/var on macOS).
        Root = new FileSystemLinkResolver().Resolve(created);
    }

    public string Root { get; }

    public string Folder(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;

    /// <summary>Creates a folder link at <paramref name="name"/> pointing to <paramref name="target"/>, or skips the test
    /// where this account may not create links (Windows without developer mode).</summary>
    public string FolderLink(string name, string target)
    {
        var link = Path.Combine(Root, name);
        try
        {
            Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"This account cannot create symbolic links: {exception.Message}");
        }
        return link;
    }

    public FileSystemLinkResolver CreateSut() => new(_ => true);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
