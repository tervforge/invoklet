using System.Runtime.Versioning;
using Invoklet.Sandbox.MacOS;
using Invoklet.Sandbox.Probe;
using Invoklet.Sandbox.Tests.Confinement;
using Invoklet.Sandbox.Tests.Infrastructure;
using Invoklet.Sandbox.Tests.Launcher;
using Xunit;

namespace Invoklet.Sandbox.Tests.MacOS;

/// <summary>The confinement set against the macOS sandbox, and what only macOS needs.</summary>
[SupportedOSPlatform("macos")]
public sealed class MacConfinementTests : ConfinementTests
{
    protected override ISandbox CreateSandbox()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The macOS sandbox runs on macOS only.");
        return new MacSandbox(new MacSystem(), LauncherFixture.LauncherPath);
    }

    protected override bool StopsTheRunWhenTheProgramExits => true;

    [Fact]
    public async Task Signal_ProcessesGranted_ProcessOutsideIsStillDenied()
    {
        // Arrange
        var sut = CreateSandbox();
        using var fixture = new ConfinementFixture();
        var policy = ProbeRunner.MinimalPolicy().AllowProgram(DotnetHost.Executable).Build();

        // Act
        var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Signal, TestProcessId);

        // Assert
        Assert.True(result.WasDenied, result.Output);
    }

    [Fact]
    public async Task Read_HomeFolderFile_IsDenied()
    {
        // Arrange
        var sut = CreateSandbox();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var file = Path.Combine(home, ".invoklet-sandbox-test");
        await File.WriteAllTextAsync(file, "home", Token);
        try
        {
            using var fixture = new ConfinementFixture();
            var policy = ProbeRunner.MinimalPolicy().Build();

            // Act
            var result = await ProbeRunner.RunAsync(sut, policy, fixture.Granted, Token, ProbeProtocol.Read, file);

            // Assert
            Assert.True(result.WasDenied, result.Output);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
