using Invoklet.Sandbox.Windows;
using Moq;

namespace Invoklet.Sandbox.Tests.Windows;

/// <summary>A Windows that has everything the sandbox needs, until a test takes something away.</summary>
internal sealed class WindowsProbeFixture
{
    public Mock<IWindowsSystem> System { get; } = new();

    public WindowsProbeFixture()
    {
        System.SetupGet(system => system.BuildNumber).Returns(26100);
        System.Setup(system => system.HasAppContainerProfiles()).Returns(true);
    }

    public WindowsProbe CreateSut() => new(System.Object);
}
