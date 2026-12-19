using Moq;

namespace Invoklet.Sandbox.Tests.Policy;

internal sealed class SandboxPolicyBuilderFixture
{
    public Mock<ISandboxPathNormalizer> Normalizer { get; } = new(MockBehavior.Strict);

    public SandboxPolicyBuilderFixture()
    {
        Normalizer.Setup(x => x.PathComparer).Returns(StringComparer.Ordinal);
    }

    /// <summary>The normalizer turns <paramref name="given"/> into <paramref name="normalized"/>.</summary>
    public void SetupPath(string given, string normalized) =>
        Normalizer.Setup(x => x.Normalize(given)).Returns(normalized);

    public void SetupRejectedPath(string given, string reason) =>
        Normalizer.Setup(x => x.Normalize(given)).Throws(new SandboxPolicyException(reason));

    public SandboxPolicyBuilder CreateSut() => new(Normalizer.Object);
}
