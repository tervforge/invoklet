using Xunit;

namespace Invoklet.Sandbox.Tests.Architecture;

// The module must stay usable outside Invoklet, so it may not reference any other Invoklet assembly.
[Trait("Platform", "Independent")]
public sealed class ModuleDependenciesTests
{
    [Fact]
    public void SandboxAssembly_References_NoInvokletAssembly()
    {
        // Arrange
        var assembly = typeof(SandboxPolicy).Assembly;

        // Act
        var invokletReferences = assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .Where(name => name is not null && name.StartsWith("Invoklet", StringComparison.Ordinal))
            .ToList();

        // Assert
        Assert.Empty(invokletReferences);
    }
}
