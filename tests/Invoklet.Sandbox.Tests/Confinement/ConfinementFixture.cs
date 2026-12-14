namespace Invoklet.Sandbox.Tests.Confinement;

/// <summary>Two temporary folders, one the tests grant and one they do not, each with one file, removed on dispose.
/// The paths are real paths (on macOS <c>/private/var</c>), as the policy builder resolves them too.</summary>
internal sealed class ConfinementFixture : IDisposable
{
    public ConfinementFixture()
    {
        var created = Directory.CreateTempSubdirectory("invoklet-sandbox-confinement-").FullName;
        Root = new FileSystemLinkResolver().Resolve(created);
        Granted = Directory.CreateDirectory(Path.Combine(Root, "granted")).FullName;
        Other = Directory.CreateDirectory(Path.Combine(Root, "other")).FullName;
        GrantedFile = Path.Combine(Granted, "file.txt");
        OtherFile = Path.Combine(Other, "file.txt");
        File.WriteAllText(GrantedFile, "granted");
        File.WriteAllText(OtherFile, "other");
    }

    public string Root { get; }

    public string Granted { get; }

    public string Other { get; }

    public string GrantedFile { get; }

    public string OtherFile { get; }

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
