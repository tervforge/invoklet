using Invoklet.Contracts;
using Invoklet.Format.MdRun;
using Invoklet.Services;
using Invoklet.Services.Examples;
using Invoklet.Services.Preferences;
using Invoklet.Windows.Models;
using Moq;
using Xunit;

namespace Invoklet.NonUI.Tests.App.Services.Examples;

// The Examples panel: sample scripts bundled in the application, opened as untitled, unsaved copies —
// never run, never written to disk, one tab per example.
public class ExampleScriptsTests
{
    // ── The bundled set ──────────────────────────────────────────────────────

    [Fact]
    public void TheBundledExamples_Should_BeTheStarterSet_InOrder_WithReadableTitles()
    {
        var examples = ExampleScripts.All;

        Assert.Equal(
            ["quick-start.inv", "expression-kind.inv", "program-kind.inv",
             "products-overview.inv", "live-output.inv", "formatted-code.inv", "debugging-loop.inv",
             "records-and-patterns.inv", "record-structs-and-property-patterns.inv",
             "raw-strings-and-list-patterns.inv", "required-members-and-generic-math.inv",
             "primary-constructors-and-collections.inv", "params-collections-and-lock.inv", "extension-members-and-field.inv",
             "unions.inv", "closed-hierarchies.inv", "more-csharp-15.inv", "vb-quick-start.inv", "vb-program-kind.inv"],
            examples.Select(e => e.Id));
        Assert.Equal(
            ["Quick start", "Expression kind", "Program kind",
             "Products overview", "Live output", "Formatted code output", "Debugging loop",
             "Records and patterns", "Record structs and property patterns",
             "Raw strings and list patterns", "Required members and generic math",
             "Primary constructors and collection expressions", "Params collections and the Lock type",
             "Extension members and the field keyword",
             "Unions", "Closed hierarchies", "More of C# 15", "Visual Basic quick start", "Visual Basic program"],
            examples.Select(e => e.Title));
        // Each in its language's Samples folder, whatever separator the build kept in the resource name.
        Assert.Equal(
            ["csharp/getting-started", "csharp/getting-started", "csharp/getting-started",
             "csharp/output", "csharp/output", "csharp/output", "csharp/debugging",
             "csharp/csharp-9", "csharp/csharp-10", "csharp/csharp-11", "csharp/csharp-11", "csharp/csharp-12",
             "csharp/csharp-13", "csharp/csharp-14", "csharp/csharp-15", "csharp/csharp-15", "csharp/csharp-15",
             "vb/getting-started", "vb/getting-started"],
            examples.Select(e => e.Folder));
        Assert.DoesNotContain(examples, e => e.Id.Contains("analyzer", StringComparison.Ordinal)); // the broken-on-purpose demo
    }

    [Fact]
    public void EveryExample_Should_BeAValidScript_OfItsDeclaredLanguageAndKind()
    {
        foreach (var example in ExampleScripts.All)
        {
            var parsed = MdRunParser.Parse(example.Text);
            Assert.Null(parsed.Error);
            var document = Assert.IsType<MdRunDocument>(parsed.Document);
            Assert.Equal(document.FrontMatter.Language, example.Language);
            Assert.Equal(document.FrontMatter.Kind, example.Kind);
            Assert.False(string.IsNullOrWhiteSpace(document.RunCode), example.Id);
        }
        Assert.Contains(ExampleScripts.All, e => e.Kind == MdRunKind.Expression);
        Assert.Contains(ExampleScripts.All, e => e.Kind == MdRunKind.Program);
        Assert.Contains(ExampleScripts.All, e => e.Language == MdRunLanguage.Vb);
    }

    [Theory]
    [InlineData("getting-started", "Getting started")]
    [InlineData("csharp-9", "C# 9")]
    [InlineData("csharp-15", "C# 15")]
    [InlineData("csharp", "C#")]
    [InlineData("vb", "Visual Basic")]
    [InlineData("vb/getting-started", "Visual Basic / Getting started")]
    [InlineData("", "")]
    public void FolderTitle_Should_ReadAsWords(string folder, string expected) =>
        Assert.Equal(expected, ExampleScript.FolderTitle(folder));

    // An assembly without example resources (or with unreadable ones) gives an empty list, not an error.
    [Fact]
    public void WithoutResources_Should_GiveNoExamples()
        => Assert.Empty(ExampleScripts.Load(typeof(ExampleScriptsTests).Assembly));

    [Theory]
    [InlineData("---\nkind: Statements\n---\n\n# My sample\n\ntext", "x.inv", "My sample")]
    [InlineData("---\nkind: Statements\n---\n\nno heading", "first-steps.inv", "First steps")]
    public void TitleOf_Should_UseTheFirstHeading_ElseTheFileName(string text, string id, string expected)
        => Assert.Equal(expected, ExampleScripts.TitleOf(text, id));

    // ── Opening ──────────────────────────────────────────────────────────────

    private static (MainWindowViewModel Vm, Mock<IFileSystemService> FileSystem, string Folder) CreateViewModel()
    {
        var folder = Directory.CreateTempSubdirectory("Invoklet-examples-test").FullName;
        var fileSystem = new Mock<IFileSystemService>();
        fileSystem.Setup(f => f.Folder).Returns(folder);
        fileSystem.Setup(f => f.GetFilesTreeAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var prefs = new Mock<IPreferencesService>();
        prefs.Setup(p => p.Layout).Returns(new LayoutSettings());
        prefs.Setup(p => p.Session).Returns(new SessionSettings());
        prefs.Setup(p => p.Keyboard).Returns(new KeyboardSettings());

        var vm = new MainWindowViewModel(
            sdkProviders: [],
            fileSystemService: fileSystem.Object,
            windowService: new Mock<IWindowService>().Object,
            prefs: prefs.Object,
            languageRegistry: new LanguageHostRegistry());
        return (vm, fileSystem, folder);
    }

    [Fact]
    public void OpeningAnExample_Should_OpenAnUntitledCopy_WithoutTouchingTheQueriesFolder()
    {
        var (vm, fileSystem, folder) = CreateViewModel();
        try
        {
            var example = vm.Examples.Single(e => e.Id == "program-kind.inv");

            vm.OpenExample(example);

            var tab = vm.ActiveTab!;
            Assert.Null(tab.FilePath);
            Assert.Same(example, tab.Example);
            Assert.Equal("Program kind", tab.FileName); // the tab title, and Save As's suggested name
            Assert.Equal(MdRunKind.Program, tab.NewFileKind);
            Assert.Empty(Directory.EnumerateFileSystemEntries(folder));
            fileSystem.Verify(f => f.CreateNewFile(It.IsAny<string>(), It.IsAny<MdRunLanguage>(), It.IsAny<MdRunKind>(), It.IsAny<string>()),
                Times.Never);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    // The same example again: its open untitled tab comes to the front, no second copy.
    [Fact]
    public void OpeningTheSameExampleTwice_Should_ReuseItsTab()
    {
        var (vm, _, folder) = CreateViewModel();
        try
        {
            var quickStart = vm.Examples[0];
            vm.OpenExample(quickStart);
            var tab = vm.ActiveTab;
            vm.OpenExample(vm.Examples[1]);
            var count = vm.Tabs.Count;

            vm.OpenExample(quickStart);

            Assert.Same(tab, vm.ActiveTab);
            Assert.Equal(count, vm.Tabs.Count);
            Assert.Single(vm.Tabs, t => t.Example == quickStart);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void TheSamplesBundle_Should_NotShowTheNoExamplesHint_WhenThereAreExamples()
    {
        var (vm, _, folder) = CreateViewModel();
        try
        {
            Assert.False(vm.ShowNoExamplesHint);
            Assert.Null(vm.ConnectionNavigation); // no store given: the Connections bundle is hidden
            Assert.False(vm.HasConnectionNavigation);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
