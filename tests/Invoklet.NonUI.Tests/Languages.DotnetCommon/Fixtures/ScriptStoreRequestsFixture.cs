using System.Text;
using Invoklet.Contracts;
using Invoklet.Languages.DotnetCommon;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Invoklet.NonUI.Tests.Languages.DotnetCommon.Fixtures;

internal sealed class ScriptStoreRequestsFixture
{
    public Mock<IScriptStoreHost> Host { get; } = new();
    public MemoryStream ScriptInput { get; } = new();

    public ScriptStoreRequestsFixture()
    {
        Host.SetupGet(host => host.ScriptInput).Returns(ScriptInput);
        Host.Setup(host => host.RequestSecretAccess(It.IsAny<string>(), It.IsAny<bool>()))
            .Returns((string name, bool isSave) => new SecretAccess("script.md", name, isSave));
    }

    public ScriptStoreRequests CreateSut() => new(Host.Object, NullLogger.Instance);

    /// <summary>What the script got on its stdin.</summary>
    public string Answer => Encoding.UTF8.GetString(ScriptInput.ToArray());

    public static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
}
