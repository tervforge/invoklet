using Moq;

namespace Invoklet.Sandbox.Tests.Policy;

internal sealed class SandboxPathNormalizerFixture
{
    public Mock<ILinkResolver> Links { get; } = new();

    public SandboxPathNormalizerFixture()
    {
        // No links unless a test sets one up.
        Links.Setup(x => x.Resolve(It.IsAny<string>())).Returns((string path) => path);
    }

    /// <summary>The file system root of this operating system: <c>C:\</c> on Windows, <c>/</c> elsewhere.</summary>
    public string Root { get; } = OperatingSystem.IsWindows() ? @"C:\" : "/";

    /// <summary>An absolute path under <see cref="Root"/> made of <paramref name="parts"/>.</summary>
    public string Absolute(params string[] parts) => Path.Combine([Root, .. parts]);

    public void SetupLink(string path, string target) => Links.Setup(x => x.Resolve(path)).Returns(target);

    public SandboxPathNormalizer CreateSut() => new(Links.Object);
}
