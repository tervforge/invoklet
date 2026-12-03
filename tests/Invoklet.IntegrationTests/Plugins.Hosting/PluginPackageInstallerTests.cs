using Invoklet.Plugins.Hosting;
using Xunit;

namespace Invoklet.IntegrationTests;

// Removal reads the installed packages on disk, so these run against a real temporary folder.
[Trait("Category", "Integration")]
public sealed class PluginPackageInstallerTests : IDisposable
{
    private readonly PluginPackageInstallerFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void Install_ALibraryPackage_IsApprovedAndManagedLikeAConnector()
    {
        // Arrange
        var sut = _fixture.CreateSut();
        using var package = sut.PrepareArchive(_fixture.PackLibrary("example.library.shared", withEntryAssembly: true));

        // Act
        sut.Install(package);

        // Assert
        var entry = Assert.Single(_fixture.Store.Read().Entries);
        Assert.Equal(["library"], entry.Roles);
        Assert.True(PluginPackageInstaller.IsManaged(entry));
    }

    [Fact]
    public void PrepareArchive_ALibraryWithoutItsEntryAssembly_IsRejected()
    {
        // Arrange
        var sut = _fixture.CreateSut();
        var path = _fixture.PackLibrary("example.library.shared", withEntryAssembly: false);

        // Act
        var error = Assert.Throws<InvalidOperationException>(() => sut.PrepareArchive(path));

        // Assert
        Assert.Equal("The plugin entry assembly is missing.", error.Message);
    }

    [Fact]
    public void InstallFromFeed_FailureToStageTheUpdate_RollsBackItsNewDependency()
    {
        // Arrange
        var parent = PluginPackageInstallerFixture.Parent;
        var child = PluginPackageInstallerFixture.Child;
        _fixture.Install(parent, "Ocean");
        var installed = Assert.Single(_fixture.Store.Read().Entries);
        _fixture.OccupyDestination(parent, "2.0.0");
        var sut = _fixture.CreateSut();
        using var dependency = sut.PrepareArchive(_fixture.PackTheme(child, "1.0.0", "Reef"));
        using var next = sut.PrepareArchive(_fixture.PackTheme(parent, "2.0.0", "Ocean", child));

        // Act
        Assert.Throws<InvalidOperationException>(() => sut.InstallFromFeed([dependency, next], PluginSession.Empty, [installed]));

        // Assert
        var selected = Assert.Single(_fixture.Store.Read().Entries);
        Assert.Equal(installed.Version, selected.Version);
        Assert.Equal(installed.ContentHash, selected.ContentHash);
        Assert.True(Directory.Exists(_fixture.InstalledDirectory(parent)));
        Assert.False(Directory.Exists(_fixture.InstalledDirectory(child)));
    }

    [Fact]
    public void CheckFeedInstallation_UpdateWouldCreateACycleWithAnInstalledDependant_RefusesIt()
    {
        // Arrange
        var parent = PluginPackageInstallerFixture.Parent;
        var child = PluginPackageInstallerFixture.Child;
        _fixture.Install(parent, "Ocean");
        _fixture.Install(child, "Reef", parent);
        var installed = _fixture.Store.Read().Entries.Single(entry => entry.Id == parent);
        var sut = _fixture.CreateSut();
        using var next = sut.PrepareArchive(_fixture.PackTheme(parent, "2.0.0", "Ocean", child));

        // Act
        var error = Assert.Throws<PluginRegistrationException>(() => sut.CheckFeedInstallation([next], PluginSession.Empty, [installed]));

        // Assert
        Assert.Equal($"Plugin '{parent}' has a circular dependency.", error.Message);
        Assert.False(Directory.Exists(_fixture.InstalledDirectory(parent, "2.0.0")));
    }

    [Fact]
    public void InstallFromFeed_InventoriedVersionChangedSinceApproval_RefusesAnOutdatedUpdate()
    {
        // Arrange
        var id = PluginPackageInstallerFixture.Parent;
        _fixture.Install(id, "Ocean");
        var original = Assert.Single(_fixture.Store.Read().Entries);
        var sut = _fixture.CreateSut();
        using var approved = sut.PrepareArchive(_fixture.PackTheme(id, "2.0.0", "Ocean"));
        using var newer = sut.PrepareArchive(_fixture.PackTheme(id, "3.0.0", "Ocean"));
        sut.CheckFeedInstallation([approved], PluginSession.Empty, [original]);
        sut.InstallFromFeed([newer], PluginSession.Empty, [original]);

        // Act
        Assert.Throws<PluginRegistrationException>(() => sut.InstallFromFeed([approved], PluginSession.Empty, [original]));

        // Assert
        Assert.Equal("3.0.0", Assert.Single(_fixture.Store.Read().Entries).Version);
        Assert.False(Directory.Exists(_fixture.InstalledDirectory(id, "2.0.0")));
    }

    [Fact]
    public void InstallFromFeed_UpdateOfADisabledPlugin_KeepsItDisabled()
    {
        // Arrange
        var id = PluginPackageInstallerFixture.Parent;
        _fixture.Install(id, "Ocean");
        var sut = _fixture.CreateSut();
        _fixture.Store.SetEnabled(id, false, BundledPluginCatalog.Empty);
        var installed = Assert.Single(_fixture.Store.Read().Entries);
        using var next = sut.PrepareArchive(_fixture.PackTheme(id, "2.0.0", "Ocean"));

        // Act
        sut.InstallFromFeed([next], PluginSession.Empty, [installed]);

        // Assert
        var selected = Assert.Single(_fixture.Store.Read().Entries);
        Assert.False(selected.Enabled);
        Assert.Equal("2.0.0", selected.Version);
    }

    [Theory]
    [InlineData(true, false, "1.0.0")]
    [InlineData(false, true, "1.0.0")]
    [InlineData(false, false, "2.0.0")]
    public void RestorePrevious_TwoUpdates_RestoresTheMostRecentVersionThatLoaded(bool secondBroken, bool skipRestart, string expectedVersion)
    {
        // Arrange
        var id = PluginPackageInstallerFixture.Parent;
        _fixture.Install(id, "Ocean");
        var firstSession = _fixture.Load();
        _fixture.UpdateTheme(id, session: firstSession, broken: secondBroken);
        var secondSession = skipRestart ? firstSession : _fixture.Load();
        var selected = _fixture.UpdateTheme(id, "3.0.0", secondSession, broken: true);
        var failedSession = _fixture.Load();
        var sut = _fixture.CreateSut();

        // Act
        sut.RestorePrevious(selected, failedSession);

        // Assert
        Assert.Equal(expectedVersion, Assert.Single(_fixture.Store.Read().Entries).Version);
        Assert.Equal(expectedVersion, _fixture.Load().Find(id)?.Manifest.Version);
    }

    [Fact]
    public void InstallFromFeed_ThreeUpdatesWithoutRestart_KeepsOnlyTheLoadedAndPreviousApprovedVersions()
    {
        // Arrange
        var id = PluginPackageInstallerFixture.Parent;
        _fixture.Install(id, "Ocean");
        var session = _fixture.Load();
        _fixture.UpdateTheme(id, "2.0.0", session);
        _fixture.UpdateTheme(id, "3.0.0", session);

        // Act
        var selected = _fixture.UpdateTheme(id, "4.0.0", session);

        // Assert
        Assert.Equal(["1.0.0"], selected.RetainedVersions);
        Assert.Equal("1.0.0", selected.PreviousApproval?.Version);
        Assert.True(Directory.Exists(_fixture.InstalledDirectory(id)));
        Assert.True(Directory.Exists(_fixture.InstalledDirectory(id, "4.0.0")));
        Assert.False(Directory.Exists(_fixture.InstalledDirectory(id, "2.0.0")));
        Assert.False(Directory.Exists(_fixture.InstalledDirectory(id, "3.0.0")));
    }

    [Fact]
    public void RestorePrevious_RetainedPackageChanged_LeavesTheInstalledVersionSelected()
    {
        // Arrange
        var id = PluginPackageInstallerFixture.Parent;
        _fixture.Install(id, "Ocean");
        var selected = _fixture.UpdateTheme(id);
        _fixture.ChangeInstalled(id);
        var sut = _fixture.CreateSut();

        // Act
        var error = Assert.Throws<PluginRegistrationException>(() => sut.RestorePrevious(selected, PluginSession.Empty));

        // Assert
        Assert.Contains("contents no longer match the approval", error.Message);
        Assert.Equal(selected.Version, Assert.Single(_fixture.Store.Read().Entries).Version);
    }

    [Fact]
    public void RestorePrevious_ARequiredPluginWasDisabled_LeavesTheInstalledVersionSelected()
    {
        // Arrange
        var id = PluginPackageInstallerFixture.Parent;
        var dependency = PluginPackageInstallerFixture.Child;
        _fixture.Install(dependency, "Reef");
        _fixture.Install(id, "Ocean", dependency);
        var selected = _fixture.UpdateTheme(id);
        _fixture.Store.SetEnabled(dependency, false, BundledPluginCatalog.Empty);
        var sut = _fixture.CreateSut();

        // Act
        var error = Assert.Throws<PluginRegistrationException>(() => sut.RestorePrevious(selected, PluginSession.Empty));

        // Assert
        Assert.Contains(dependency, error.Message);
        Assert.Equal(selected.Version, _fixture.Store.Read().Entries.Single(entry => entry.Id == id).Version);
    }

    [Theory]
    [InlineData("2.0.0", 1, "needs Invoklet 2.0.0 or newer")]
    [InlineData(null, 2, "written for theme contract 2")]
    public void RestorePrevious_AnInstalledDependencyIsIncompatible_LeavesTheInstalledVersionSelected(
        string? minimumInvoklet, int contract, string reason)
    {
        // Arrange
        var id = PluginPackageInstallerFixture.Parent;
        var dependency = PluginPackageInstallerFixture.Child;
        _fixture.Install(dependency, "Reef", minimumInvoklet: minimumInvoklet, contract: contract);
        _fixture.Install(id, "Ocean", dependency);
        var selected = _fixture.UpdateTheme(id);
        var session = _fixture.Load();
        var sut = _fixture.CreateSut();

        // Act
        var error = Assert.Throws<PluginRegistrationException>(() => sut.RestorePrevious(selected, session));

        // Assert
        Assert.Contains(dependency, error.Message);
        Assert.Contains(reason, error.Message);
        Assert.Equal(selected.Version, _fixture.Store.Read().Entries.Single(entry => entry.Id == id).Version);
    }

    [Fact]
    public void RestorePrevious_AppIsTooOld_LeavesTheInstalledVersionSelected()
    {
        // Arrange
        var id = PluginPackageInstallerFixture.Parent;
        _fixture.Install(id, "Ocean", minimumInvoklet: "2.0.0");
        var selected = _fixture.UpdateTheme(id);
        var sut = _fixture.CreateSut();

        // Act
        var error = Assert.Throws<PluginRegistrationException>(() => sut.RestorePrevious(selected, PluginSession.Empty));

        // Assert
        Assert.Contains("needs Invoklet 2.0.0 or newer", error.Message);
        Assert.Equal(selected.Version, Assert.Single(_fixture.Store.Read().Entries).Version);
    }

    [Fact]
    public void Remove_AnUpdatedPlugin_RemovesItsSelectedAndRetainedVersions()
    {
        // Arrange
        var id = PluginPackageInstallerFixture.Parent;
        _fixture.Install(id, "Ocean");
        var sut = _fixture.CreateSut();
        using var next = sut.PrepareArchive(_fixture.PackTheme(id, "2.0.0", "Ocean"));
        sut.InstallFromFeed([next], PluginSession.Empty, [Assert.Single(_fixture.Store.Read().Entries)]);

        // Act
        sut.Remove(id);

        // Assert
        Assert.Empty(_fixture.Store.Read().Entries);
        Assert.False(Directory.Exists(_fixture.InstalledDirectory(id)));
        Assert.False(Directory.Exists(_fixture.InstalledDirectory(id, "2.0.0")));
    }

    [Fact]
    public void Remove_AnInstalledPackageDependsOnIt_IsRefusedAndNamesTheDependant()
    {
        // Arrange
        _fixture.Install(PluginPackageInstallerFixture.Parent, "Ocean");
        _fixture.Install(PluginPackageInstallerFixture.Child, "Reef", dependsOn: PluginPackageInstallerFixture.Parent);
        var sut = _fixture.CreateSut();

        // Act
        var error = Assert.Throws<PluginRegistrationException>(() => sut.Remove(PluginPackageInstallerFixture.Parent));

        // Assert
        Assert.Equal("Remove the plugins that depend on 'example.theme.ocean' first: Reef.", error.Message);
        Assert.Equal(2, _fixture.Store.Read().Entries.Count);
        Assert.True(Directory.Exists(_fixture.InstalledDirectory(PluginPackageInstallerFixture.Parent)));
    }

    [Fact]
    public void Remove_NoPackageDependsOnIt_RemovesTheEntryAndTheFolder()
    {
        // Arrange
        _fixture.Install(PluginPackageInstallerFixture.Parent, "Ocean");
        _fixture.Install(PluginPackageInstallerFixture.Child, "Reef", dependsOn: PluginPackageInstallerFixture.Parent);
        var sut = _fixture.CreateSut();

        // Act
        sut.Remove(PluginPackageInstallerFixture.Child);

        // Assert
        Assert.Equal(PluginPackageInstallerFixture.Parent, Assert.Single(_fixture.Store.Read().Entries).Id);
        Assert.False(Directory.Exists(_fixture.InstalledDirectory(PluginPackageInstallerFixture.Child)));
    }

    [Fact]
    public void Remove_ADependantChangedAfterApproval_IsStillRefused()
    {
        // Arrange
        _fixture.Install(PluginPackageInstallerFixture.Parent, "Ocean");
        _fixture.Install(PluginPackageInstallerFixture.Child, "Reef", dependsOn: PluginPackageInstallerFixture.Parent);
        _fixture.ChangeInstalled(PluginPackageInstallerFixture.Child);
        var sut = _fixture.CreateSut();

        // Act
        var error = Assert.Throws<PluginRegistrationException>(() => sut.Remove(PluginPackageInstallerFixture.Parent));

        // Assert
        Assert.Equal("Remove the plugins that depend on 'example.theme.ocean' first: Reef.", error.Message);
        Assert.Equal(2, _fixture.Store.Read().Entries.Count);
        Assert.True(Directory.Exists(_fixture.InstalledDirectory(PluginPackageInstallerFixture.Parent)));
    }

    [Fact]
    public void Remove_AnotherPackageManifestIsUnreadable_IsRefusedWithoutAPath()
    {
        // Arrange
        _fixture.Install(PluginPackageInstallerFixture.Parent, "Ocean");
        _fixture.Install(PluginPackageInstallerFixture.Child, "Reef", dependsOn: PluginPackageInstallerFixture.Parent);
        _fixture.CorruptInstalledManifest(PluginPackageInstallerFixture.Child);
        var sut = _fixture.CreateSut();

        // Act
        var error = Assert.Throws<PluginRegistrationException>(() => sut.Remove(PluginPackageInstallerFixture.Parent));

        // Assert
        Assert.Equal("The manifest of 'example.theme.reef' could not be read, so its dependencies are unknown. "
            + "Remove or repair 'example.theme.reef' first.", error.Message);
        Assert.Equal(2, _fixture.Store.Read().Entries.Count);
        Assert.True(Directory.Exists(_fixture.InstalledDirectory(PluginPackageInstallerFixture.Parent)));
    }
}
