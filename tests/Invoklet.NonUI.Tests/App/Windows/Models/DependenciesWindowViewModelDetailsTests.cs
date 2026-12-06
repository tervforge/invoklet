using System.Reactive.Linq;
using Invoklet.Contracts;
using Invoklet.Format.MdRun;
using Invoklet.Windows.Models;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Windows.Models;

// The package card's dependencies, license and project page: loaded for the selected version off the
// UI thread, shown only when a source supplies them, and never in the way of adding the package.
public class DependenciesWindowViewModelDetailsTests
{
    private static readonly PackageSearchResult Json = new("Newtonsoft.Json", "13.0.3", "JSON", 100);

    private static PackageDetails Full() => new(
        [
            new PackageDependencyGroupInfo("net8.0", [new PackageDependencyInfo("System.Memory", ">= 4.5.5")]),
            new PackageDependencyGroupInfo("netstandard2.0", [new PackageDependencyInfo("A", ">= 1.0.0"), new PackageDependencyInfo("B", "")]),
        ],
        "MIT", "https://licenses.nuget.org/MIT", "https://www.newtonsoft.com/json");

    private static (DependenciesWindowViewModel Vm, Mock<IPackageSearchService> Search) CreateVm(
        Func<string, string?, CancellationToken, Task<PackageDetails?>> details)
    {
        var search = new Mock<IPackageSearchService>();
        search.Setup(s => s.SearchAsync(It.IsAny<string>(), It.IsAny<PackageSearchOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PackageSearchPage([Json], HasMore: false));
        search.Setup(s => s.GetVersionsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<string>)["13.0.3", "12.0.3"]);
        search.Setup(s => s.GetDetailsAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns((string id, string? version, CancellationToken ct) => details(id, version, ct));
        var cache = new Mock<ILocalPackageCacheService>();
        cache.Setup(c => c.GetCachedPackages()).Returns([]);
        var sources = new Mock<INuGetSourceStore>();
        sources.Setup(s => s.Load()).Returns([new NuGetSource("nuget.org", "https://api.nuget.org/v3/index.json")]);
        var vm = new DependenciesWindowViewModel(search.Object, cache.Object, sources.Object, TimeSpan.Zero);
        vm.SetFrontMatter(new MdRunFrontMatter());
        return (vm, search);
    }

    private static async Task SelectAsync(DependenciesWindowViewModel vm)
    {
        vm.Online.SearchText = "newtonsoft";
        await vm.PendingSearch;
        vm.Online.SelectedPackage = vm.Online.Packages.Single();
        await vm.PendingVersions;
        await vm.PendingDetails;
    }

    [Fact]
    public async Task TheCard_Should_ShowDependenciesLicenseAndProjectPage_WhenTheSourceSuppliesThem()
    {
        var (vm, search) = CreateVm((_, _, _) => Task.FromResult<PackageDetails?>(Full()));

        await SelectAsync(vm);

        Assert.Equal(["net8.0", "System.Memory (>= 4.5.5)", "netstandard2.0", "A (>= 1.0.0)", "B"],
            vm.Metadata.Dependencies.Select(l => l.Text));
        Assert.Equal([true, false, true, false, false], vm.Metadata.Dependencies.Select(l => l.IsHeader));
        Assert.True(vm.Metadata.HasDependencies);
        Assert.False(vm.Metadata.HasNoDependencies);
        Assert.Equal("MIT", vm.Metadata.License);
        Assert.Equal("https://licenses.nuget.org/MIT", vm.Metadata.LicenseUrl);
        Assert.Equal("https://www.newtonsoft.com/json", vm.Metadata.ProjectUrl);
        Assert.False(vm.Metadata.IsLoading);
        Assert.Null(vm.Metadata.Error);
        search.Verify(s => s.GetDetailsAsync("Newtonsoft.Json", "13.0.3", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task APackageThatSaysNothing_Should_ShowNoDetailSections()
    {
        var (vm, _) = CreateVm((_, _, _) => Task.FromResult<PackageDetails?>(null));

        await SelectAsync(vm);

        Assert.False(vm.Metadata.HasDependencies);
        Assert.False(vm.Metadata.HasNoDependencies); // nothing is known, so nothing is claimed
        Assert.False(vm.Metadata.HasLicense);
        Assert.False(vm.Metadata.HasProjectUrl);
        Assert.False(vm.Metadata.IsLoading);
    }

    [Fact]
    public async Task ADescribedPackageWithoutDependencies_Should_SayItHasNone()
    {
        var (vm, _) = CreateVm((_, _, _) => Task.FromResult<PackageDetails?>(new PackageDetails([], null, null, null)));

        await SelectAsync(vm);

        Assert.True(vm.Metadata.HasNoDependencies);
        Assert.False(vm.Metadata.HasDependencies);
    }

    [Fact]
    public async Task ALicenseGivenOnlyAsAnAddress_Should_BeShownAsThatAddress()
    {
        var (vm, _) = CreateVm((_, _, _) => Task.FromResult<PackageDetails?>(new PackageDetails([], null, "https://example.test/license", null)));

        await SelectAsync(vm);

        Assert.Equal("https://example.test/license", vm.Metadata.License);
        Assert.True(vm.Metadata.HasLicenseLink);
    }

    [Fact]
    public async Task AFailedLookup_Should_BeReported_WithoutStoppingThePackageFromBeingAdded()
    {
        var (vm, _) = CreateVm((_, _, _) => throw new InvalidOperationException("The package source could not be reached."));

        await SelectAsync(vm);

        Assert.Equal("Couldn't load the package details: The package source could not be reached.", vm.Metadata.Error);
        Assert.False(vm.Metadata.IsLoading);
        Assert.False(vm.Metadata.HasDependencies);
        Assert.True(await vm.AddPackageCommand.CanExecute.FirstAsync());
        vm.AddPackageCommand.Execute().Subscribe();
        Assert.True(vm.ApplyChanges());
    }

    [Fact]
    public async Task ChoosingAnotherVersion_Should_LoadThatVersionsDetails_AndDropAnAnswerForTheOldOne()
    {
        var late = new TaskCompletionSource<PackageDetails?>();
        var requested = new List<string?>();
        var firstRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (vm, _) = CreateVm((_, version, _) =>
        {
            lock (requested) requested.Add(version);
            if (version == "13.0.3") firstRequested.TrySetResult();
            return version == "13.0.3"
                ? late.Task
                : Task.FromResult<PackageDetails?>(new PackageDetails([], "Apache-2.0", null, null));
        });
        vm.Online.SearchText = "newtonsoft";
        await vm.PendingSearch;
        vm.Online.SelectedPackage = vm.Online.Packages.Single();
        await vm.PendingVersions;
        await firstRequested.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(vm.Metadata.IsLoading);

        vm.Versions.Selected = "12.0.3";
        await vm.PendingDetails;
        late.SetResult(Full()); // the first answer arrives after the user moved on
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(["13.0.3", "12.0.3"], requested);
        Assert.Equal("Apache-2.0", vm.Metadata.License);
        Assert.False(vm.Metadata.HasDependencies);
        Assert.False(vm.Metadata.IsLoading);
    }

    [Fact]
    public async Task GoingBackToAVersion_Should_UseTheEarlierAnswer()
    {
        var calls = 0;
        var (vm, _) = CreateVm((_, _, _) =>
        {
            calls++;
            return Task.FromResult<PackageDetails?>(Full());
        });
        await SelectAsync(vm);

        vm.Versions.Selected = "12.0.3";
        await vm.PendingDetails;
        vm.Versions.Selected = "13.0.3";
        await vm.PendingDetails;

        Assert.Equal(2, calls);
        Assert.Equal("MIT", vm.Metadata.License);
    }

    [Fact]
    public async Task OpenLink_Should_OnlyOpenTheAddressesTheCardShows()
    {
        var (vm, _) = CreateVm((_, _, _) => Task.FromResult<PackageDetails?>(Full()));
        var opened = new List<Uri>();
        vm.Metadata.LinkLauncher = uri =>
        {
            opened.Add(uri);
            return Task.CompletedTask;
        };
        await SelectAsync(vm);

        await vm.Metadata.OpenLinkCommand.Execute("https://www.newtonsoft.com/json");
        await vm.Metadata.OpenLinkCommand.Execute("https://licenses.nuget.org/MIT");
        await vm.Metadata.OpenLinkCommand.Execute("https://elsewhere.test/");
        await vm.Metadata.OpenLinkCommand.Execute("file:///etc/passwd");

        Assert.Equal(["https://www.newtonsoft.com/json", "https://licenses.nuget.org/MIT"], opened.Select(u => u.AbsoluteUri));
    }

    [Fact]
    public async Task ALinkThatCantBeOpened_Should_BeReported()
    {
        var (vm, _) = CreateVm((_, _, _) => Task.FromResult<PackageDetails?>(Full()));
        vm.Metadata.LinkLauncher = _ => throw new InvalidOperationException("No application opened the address.");
        await SelectAsync(vm);

        await vm.Metadata.OpenLinkCommand.Execute("https://www.newtonsoft.com/json");

        Assert.Equal("Couldn't open the link: No application opened the address.", vm.Metadata.Error);
    }
}
