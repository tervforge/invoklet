using Xunit;

namespace Invoklet.Sandbox.Tests.Policy;

// The normalizer is mocked and the "paths" are opaque labels, so nothing here depends on the operating system.
[Trait("Platform", "Independent")]
public sealed class SandboxPolicyBuilderTests
{
    [Fact]
    public void Build_NothingAllowed_DeniesEverything()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.Build();

        // Assert
        Assert.Empty(policy.ReadPaths);
        Assert.Empty(policy.WritePaths);
        Assert.Equal(ProcessAccess.None, policy.ProcessAccess);
        Assert.Empty(policy.AllowedPrograms);
        Assert.Equal(NetworkAccess.None, policy.Network);
        Assert.Null(policy.MemoryLimitBytes);
        Assert.Null(policy.ProcessLimit);
        Assert.Null(policy.TimeLimit);
    }

    [Fact]
    public void AllowRead_Path_AddsNormalizedPathToReadOnly()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        fixture.SetupPath("given", "normalized");
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.AllowRead("given").Build();

        // Assert
        Assert.Equal(["normalized"], policy.ReadPaths);
        Assert.Empty(policy.WritePaths);
    }

    [Fact]
    public void AllowWrite_Path_AddsNormalizedPathToWriteOnly()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        fixture.SetupPath("given", "normalized");
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.AllowWrite("given").Build();

        // Assert
        Assert.Equal(["normalized"], policy.WritePaths);
        Assert.Empty(policy.ReadPaths);
    }

    [Fact]
    public void AllowRead_TwoSpellingsOfOnePath_KeepsOne()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        fixture.SetupPath("first", "normalized");
        fixture.SetupPath("second", "normalized");
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.AllowRead("first").AllowRead("second").Build();

        // Assert
        Assert.Equal(["normalized"], policy.ReadPaths);
    }

    [Fact]
    public void AllowRead_RejectedPath_ThrowsAndAddsNothing()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        fixture.SetupRejectedPath("bad", "The sandbox path \"bad\" is relative; give a full path.");
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.AllowRead("bad"));
        var policy = sut.Build();

        // Assert
        var policyException = Assert.IsType<SandboxPolicyException>(exception);
        Assert.Contains("\"bad\"", policyException.Message, StringComparison.Ordinal);
        Assert.Empty(policy.ReadPaths);
    }

    [Fact]
    public void AllowProgram_Path_ListsOnlyThatProgram()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        fixture.SetupPath("tool", "normalized-tool");
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.AllowProgram("tool").Build();

        // Assert
        Assert.Equal(ProcessAccess.Listed, policy.ProcessAccess);
        Assert.Equal(["normalized-tool"], policy.AllowedPrograms);
    }

    [Fact]
    public void AllowAnyProcess_AfterProgram_AllowsAnyWithoutList()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        fixture.SetupPath("tool", "normalized-tool");
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.AllowProgram("tool").AllowAnyProcess().Build();

        // Assert
        Assert.Equal(ProcessAccess.Any, policy.ProcessAccess);
        Assert.Empty(policy.AllowedPrograms);
    }

    [Fact]
    public void AllowProgram_AfterAnyProcess_StaysAny()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        fixture.SetupPath("tool", "normalized-tool");
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.AllowAnyProcess().AllowProgram("tool").Build();

        // Assert
        Assert.Equal(ProcessAccess.Any, policy.ProcessAccess);
    }

    [Fact]
    public void AllowNetwork_Called_AllowsAllNetwork()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.AllowNetwork().Build();

        // Assert
        Assert.Equal(NetworkAccess.All, policy.Network);
    }

    [Fact]
    public void Limits_PositiveValues_AreKept()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.LimitMemory(256L * 1024 * 1024).LimitProcesses(8).LimitTime(TimeSpan.FromMinutes(5)).Build();

        // Assert
        Assert.Equal(256L * 1024 * 1024, policy.MemoryLimitBytes);
        Assert.Equal(8, policy.ProcessLimit);
        Assert.Equal(TimeSpan.FromMinutes(5), policy.TimeLimit);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void LimitMemory_NotPositive_Throws(long bytes)
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.LimitMemory(bytes));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void LimitProcesses_BelowOne_Throws(int count)
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.LimitProcesses(count));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Fact]
    public void LimitTime_Zero_Throws()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.LimitTime(TimeSpan.Zero));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Fact]
    public void LimitTime_LongerThanATimerCanWait_Throws()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        var sut = fixture.CreateSut();

        // Act
        var exception = Record.Exception(() => sut.LimitTime(SandboxPolicyBuilder.MaxTimeLimit + TimeSpan.FromMilliseconds(1)));

        // Assert
        Assert.IsType<SandboxPolicyException>(exception);
    }

    [Fact]
    public void LimitTime_TheLongestATimerCanWait_IsKept()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        var sut = fixture.CreateSut();

        // Act
        var policy = sut.LimitTime(SandboxPolicyBuilder.MaxTimeLimit).Build();

        // Assert
        Assert.Equal(SandboxPolicyBuilder.MaxTimeLimit, policy.TimeLimit);
        using var timer = new Timer(_ => { }, null, SandboxPolicyBuilder.MaxTimeLimit, Timeout.InfiniteTimeSpan);
    }

    [Fact]
    public void Build_GrantAfterFirstBuild_LeavesFirstPolicyUnchanged()
    {
        // Arrange
        var fixture = new SandboxPolicyBuilderFixture();
        fixture.SetupPath("given", "normalized");
        var sut = fixture.CreateSut();
        var first = sut.Build();

        // Act
        var second = sut.AllowRead("given").AllowNetwork().Build();

        // Assert
        Assert.Empty(first.ReadPaths);
        Assert.Equal(NetworkAccess.None, first.Network);
        Assert.Equal(["normalized"], second.ReadPaths);
    }

    [Fact]
    public void DenyAll_Policy_GrantsNothing()
    {
        // Arrange
        var policy = SandboxPolicy.DenyAll;

        // Act
        var grantsAnything = policy.ReadPaths.Count > 0 || policy.WritePaths.Count > 0
            || policy.ProcessAccess != ProcessAccess.None || policy.Network != NetworkAccess.None;

        // Assert
        Assert.False(grantsAnything);
    }
}
