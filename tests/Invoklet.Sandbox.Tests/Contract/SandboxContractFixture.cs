namespace Invoklet.Sandbox.Tests.Contract;

/// <summary>A temporary folder outside every grant, with one file in it, removed on dispose.</summary>
internal sealed class SandboxContractFixture : IDisposable
{
    public SandboxContractFixture()
    {
        Folder = Directory.CreateTempSubdirectory("invoklet-sandbox-contract-").FullName;
        SecretFile = Path.Combine(Folder, "secret.txt");
        File.WriteAllText(SecretFile, "not for the script");
    }

    public string Folder { get; }

    public string SecretFile { get; }

    public string NewFile => Path.Combine(Folder, "written.txt");

    public void Dispose()
    {
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
