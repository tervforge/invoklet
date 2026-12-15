using Xunit;

namespace Invoklet.Sandbox.Tests.Processes;

[Trait("Platform", "Independent")]
public sealed class SandboxStartInfoTests
{
    [Fact]
    public void Environment_HostSecret_IsNotPassedByDefault()
    {
        // Arrange
        const string name = "INVOKLET_TEST_TOKEN_DEFAULT";
        System.Environment.SetEnvironmentVariable(name, "secret");
        try
        {
            // Act
            var sut = new SandboxStartInfo("program");

            // Assert
            Assert.False(sut.Environment.ContainsKey(name));
        }
        finally
        {
            System.Environment.SetEnvironmentVariable(name, null);
        }
    }

    [Fact]
    public void Environment_Path_IsPassedByDefault()
    {
        // Act
        var sut = new SandboxStartInfo("program");

        // Assert
        Assert.Equal(System.Environment.GetEnvironmentVariable("PATH"), sut.Environment["PATH"]);
    }

    [Fact]
    public void PassHostEnvironment_Names_PassesOnlyThose()
    {
        // Arrange
        const string wanted = "INVOKLET_TEST_TOKEN_WANTED";
        const string other = "INVOKLET_TEST_TOKEN_OTHER";
        System.Environment.SetEnvironmentVariable(wanted, "a");
        System.Environment.SetEnvironmentVariable(other, "b");
        try
        {
            // Act
            var sut = new SandboxStartInfo("program").PassHostEnvironment(wanted);

            // Assert
            Assert.Equal("a", sut.Environment[wanted]);
            Assert.False(sut.Environment.ContainsKey(other));
        }
        finally
        {
            System.Environment.SetEnvironmentVariable(wanted, null);
            System.Environment.SetEnvironmentVariable(other, null);
        }
    }

    [Fact]
    public void PassHostEnvironment_All_KeepsValuesAlreadySet()
    {
        // Arrange
        const string name = "INVOKLET_TEST_TOKEN_KEPT";
        System.Environment.SetEnvironmentVariable(name, "host");
        try
        {
            var sut = new SandboxStartInfo("program");
            sut.Environment[name] = "caller";

            // Act
            sut.PassHostEnvironment();

            // Assert
            Assert.Equal("caller", sut.Environment[name]);
        }
        finally
        {
            System.Environment.SetEnvironmentVariable(name, null);
        }
    }
}
