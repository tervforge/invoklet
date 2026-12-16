using System.Reactive.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Invoklet.Avalonia.Themes;
using Invoklet.Contracts;
using Invoklet.Contracts.IntelliSense;
using Invoklet.Format.MdRun;
using Invoklet.Runtime.UI.Tests.Infrastructure;
using Invoklet.Services;
using Invoklet.Services.BuildCache;
using Invoklet.Services.Preferences;
using Invoklet.Services.Recovery;
using Invoklet.Services.Tabs;
using Invoklet.UserControls;
using Invoklet.UserControls.Models;
using Invoklet.Windows.Models;
using Moq;
using Xunit;
using static AvaloniaEdit.TextMate.TextMate;

namespace Invoklet.Runtime.UI.Tests.App.UserControls;

// Only the tabs the user touched last keep their text and output in memory; the controls of the others stay,
// empty, and get both back from disk when the tab is selected or something needs the text. A tab with a run
// in progress, or whose run ended while it was out of sight, keeps its content.
public class EditorTabsControlResidencyTests
{
    private sealed class FixedSessionFolder(string folder) : ISessionFolder
    {
        public string? SessionFolder => folder;
    }

    // Reads can be made to fail, as a deleted or damaged file would, and writes to fail or to wait (a slow disk).
    private sealed class FlakySpill(ITabSpillStore inner) : ITabSpillStore
    {
        public bool FailReads { get; set; }
        public bool FailWrites { get; set; }
        public TaskCompletionSource? WritesWait { get; set; }

        // Complete when a write has reached the disk (and waits there, if WritesWait is set): a test waits for it instead of pausing.
        public TaskCompletionSource WriteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool TryWrite(Guid tab, ReleasedContent content) => !FailWrites && inner.TryWrite(tab, content);

        public async Task<bool> TryWriteAsync(Guid tab, ReleasedContent content)
        {
            WriteStarted.TrySetResult();
            if (WritesWait is { } wait) await wait.Task;
            return TryWrite(tab, content);
        }

        public ReleasedContent? TryRead(Guid tab) => FailReads ? null : inner.TryRead(tab);
        public void Delete(Guid tab) => inner.Delete(tab);
        public void DeleteAll() => inner.DeleteAll();
    }

    private static (EditorTabsControl Tabs, MainWindowViewModel Vm, string Folder, FlakySpill Spill) CreateHarness(
        Mock<IWindowService>? windowService = null, Mock<IBuildCacheService>? buildCache = null, string? folder = null)
    {
        folder ??= Directory.CreateTempSubdirectory("Invoklet-residency-test").FullName;
        var prefs = new Mock<IPreferencesService>();
        prefs.Setup(p => p.Layout).Returns(new LayoutSettings());
        prefs.Setup(p => p.Keyboard).Returns(new KeyboardSettings());
        prefs.Setup(p => p.Editor).Returns(new EditorSettings());
        prefs.Setup(p => p.CSharp).Returns(new CSharpLanguageSettings());
        prefs.Setup(p => p.Session).Returns(new SessionSettings());
        var fileSystem = new Mock<IFileSystemService>();
        fileSystem.Setup(f => f.Folder).Returns(folder);
        fileSystem.Setup(f => f.GetFilesTreeAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var theme = new Mock<IThemeService>();
        theme.Setup(t => t.CurrentTheme).Returns(new ActiveTheme(
            new InterfaceTheme("Test", ThemeVariant.Dark, true),
            new EditorTheme("Test", TextMateSharp.Grammars.ThemeName.DarkPlus, true)));
        var windows = windowService ?? new Mock<IWindowService>();
        var vm = new MainWindowViewModel([], fileSystem.Object, windows.Object, prefs.Object, new LanguageHostRegistry());
        var spill = new FlakySpill(new SessionSpillStore(new FixedSessionFolder(Path.Combine(folder, ".session"))));
        var tabs = new EditorTabsControl(theme.Object, windows.Object,
            new Mock<ILanguageHostRegistry>().WithCSharpIntelliSense(() => new Mock<IIntelliSenseService>().Object),
            prefs.Object, (buildCache ?? new Mock<IBuildCacheService>()).Object,
            lifecycle: new TabLifecycleManager(new RecentTabsResidencyPolicy(), spill));
        new Window { Content = tabs }.Show();
        tabs.Attach(vm);
        return (tabs, vm, folder, spill);
    }

    [AvaloniaFact]
    public async Task CloseTab_WithResults_ReleasesTheTabOutput()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var tab = await FirstTabAsync(tabs, vm);
            var control = tabs.ControlForTests(tab)!;
            control.State.Output.Append("<div>stored output</div>");
            control.State.DumpContainerBlocks["1"] = "<div>stored output</div>";

            vm.CloseTab(tab);

            Assert.Empty(control.State.Output.Content);
            Assert.Empty(control.State.DumpContainerBlocks);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    private static int Loaded(EditorTabsControl tabs, MainWindowViewModel vm) => vm.Tabs.Count(tabs.IsLoadedForTests);

    private static string EditorText(EditorTabsControl tabs, EditorTabItemViewModel tab) => tabs.ControlForTests(tab)!.State.Editor.Text;

    // A new tab is shown as soon as its editor services exist; wait until it and the releasing it causes are done.
    private static async Task AddTabAsync(EditorTabsControl tabs, MainWindowViewModel vm)
    {
        var count = vm.Tabs.Count;
        vm.NewMdRunFile();
        await tabs.TabsReadyForTests();
        await tabs.IdleForTests();
    }

    private static async Task AddTabsAsync(EditorTabsControl tabs, MainWindowViewModel vm, int count)
    {
        for (var i = 0; i < count; i++) await AddTabAsync(tabs, vm);
    }

    // The content is read back off the UI thread: wait until it is there.
    private static async Task SelectAsync(EditorTabsControl tabs, MainWindowViewModel vm, EditorTabItemViewModel tab)
    {
        vm.ActiveTab = tab;
        await TestWait.WhileAsync(() => !tabs.IsLoadedForTests(tab));
        await tabs.IdleForTests();
    }

    private static Task<EditorTabItemViewModel> FirstTabAsync(EditorTabsControl tabs, MainWindowViewModel vm)
        => TestWait.WhileAsync(() => vm.Tabs.Count == 0 || tabs.ControlForTests(vm.Tabs[0]) is null).ContinueWith(_ => vm.Tabs[0]);

    private static string Script(string code) => MdRunWriter.NewFile(code);

    [AvaloniaFact]
    public async Task Tabs_Should_KeepOnlyTheThreeUsedLastLoaded_ButEveryControlStays()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            await FirstTabAsync(tabs, vm);
            await AddTabsAsync(tabs, vm, 4);

            Assert.Equal(5, vm.Tabs.Count);
            Assert.Equal(3, Loaded(tabs, vm));
            Assert.All(vm.Tabs, tab => Assert.NotNull(tabs.ControlForTests(tab)));
            Assert.All(vm.Tabs.Take(2), tab => Assert.False(tabs.IsLoadedForTests(tab)));
            Assert.All(vm.Tabs.Skip(2), tab => Assert.True(tabs.IsLoadedForTests(tab)));
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task SelectingATabWhoseContentIsReleased_Should_BringItBack_AndReleaseTheOldestLoadedOne()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            await FirstTabAsync(tabs, vm);
            await AddTabsAsync(tabs, vm, 4);

            await SelectAsync(tabs, vm, vm.Tabs[0]);

            Assert.True(tabs.IsLoadedForTests(vm.Tabs[0]));
            Assert.False(tabs.IsLoadedForTests(vm.Tabs[2])); // the oldest of the three that were loaded
            Assert.Equal(3, Loaded(tabs, vm));
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task ATabWithARunInProgress_Should_KeepItsContent()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var running = await FirstTabAsync(tabs, vm);
            running.RunState = RunState.Run;

            await AddTabsAsync(tabs, vm, 4);

            Assert.True(tabs.IsLoadedForTests(running));
            Assert.Equal(4, Loaded(tabs, vm));
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task ATabWhoseRunEndedOutOfSight_Should_KeepItsContentUntilTheUserVisitsIt()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var finished = await FirstTabAsync(tabs, vm);
            finished.RunState = RunState.Run;
            await AddTabsAsync(tabs, vm, 4);

            finished.RunState = RunState.Idle; // ended while another tab was shown
            await AddTabAsync(tabs, vm);
            Assert.True(tabs.IsLoadedForTests(finished));

            await SelectAsync(tabs, vm, finished); // the user looks at the result ...
            foreach (var other in vm.Tabs.Skip(3).Take(3)) await SelectAsync(tabs, vm, other); // ... and moves on

            Assert.False(tabs.IsLoadedForTests(finished));
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task AnEditedTab_Should_Release_ItsText_AndGetItBackUnsaved()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var edited = await FirstTabAsync(tabs, vm);
            tabs.ControlForTests(edited)!.State.Editor.Text = "var unsaved = 1;";
            Assert.True(edited.IsDirty);

            await AddTabsAsync(tabs, vm, 4);

            Assert.False(tabs.IsLoadedForTests(edited));
            Assert.Equal("", EditorText(tabs, edited)); // it is not held in memory
            Assert.True(edited.IsDirty); // and the tab still shows it as unsaved

            await SelectAsync(tabs, vm, edited);

            Assert.Equal("var unsaved = 1;", EditorText(tabs, edited));
            Assert.True(edited.IsDirty);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task AReleasedTab_Should_KeepItsBreakpoints_AndGetItsCaretAndOutputBack()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var path = Path.Combine(folder, "A.inv");
            File.WriteAllText(path, Script("var a = 1;\nvar b = 2;\nvar c = 3;\n"));
            vm.OpenTab(path);
            await tabs.TabsReadyForTests();
            var file = vm.Tabs[0];
            var control = tabs.ControlForTests(file)!;
            var editor = control.State.Editor;
            editor.AddBreakpoint(2);
            editor.Breakpoints.Single().Condition = "a > 0";
            editor.CaretOffset = 4;
            control.State.Output.Append("<div>result 42</div>");

            await AddTabsAsync(tabs, vm, 4);
            Assert.False(tabs.IsLoadedForTests(file));
            Assert.Equal("", control.State.Output.Content);
            Assert.Equal("a > 0", Assert.Single(editor.Breakpoints).Condition); // the gutter is not released

            await SelectAsync(tabs, vm, file);

            Assert.Equal(4, editor.CaretOffset);
            Assert.Equal("<div>result 42</div>", control.State.Output.Content);
            Assert.Equal(2, Assert.Single(editor.Breakpoints).Line);
            Assert.False(file.IsDirty);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task ASavedTab_Should_ShowWhatItsFileHoldsNow_WhenSelectedAgain()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var path = Path.Combine(folder, "A.inv");
            File.WriteAllText(path, Script("var a = 1;\n"));
            vm.OpenTab(path);
            await tabs.TabsReadyForTests();
            var file = vm.Tabs[0];
            await AddTabsAsync(tabs, vm, 4);
            Assert.False(tabs.IsLoadedForTests(file));

            File.WriteAllText(path, Script("var changed = 2;\n"));
            await SelectAsync(tabs, vm, file);

            Assert.Contains("var changed = 2;", EditorText(tabs, file));
            Assert.False(file.IsDirty);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task SavingAReleasedEditedTab_Should_WriteItsText_NotAnEmptyEditor()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var path = Path.Combine(folder, "A.inv");
            File.WriteAllText(path, Script("var a = 1;\n"));
            vm.OpenTab(path);
            await tabs.TabsReadyForTests();
            var file = vm.Tabs[0];
            tabs.ControlForTests(file)!.State.Editor.Text = "var edited = 3;\n";
            await AddTabsAsync(tabs, vm, 4);
            Assert.False(tabs.IsLoadedForTests(file));

            await file.EnsureContent(); // what saving does first
            file.WriteToFile!(path);

            Assert.Contains("var edited = 3;", File.ReadAllText(path));
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task TheCheckpointOfAReleasedTab_Should_HaveItsText()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var edited = await FirstTabAsync(tabs, vm);
            tabs.ControlForTests(edited)!.State.Editor.Text = "var unsaved = 1;";
            await AddTabsAsync(tabs, vm, 4);
            Assert.False(tabs.IsLoadedForTests(edited));

            var snapshot = edited.CaptureRecovery!();

            Assert.Equal("var unsaved = 1;", snapshot.EditorText);
            Assert.True(snapshot.IsDirty);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task TextThatCannotBeReadBack_Should_BeReported_AndNeverBeReplacedByAnEmptyEditor()
    {
        var windows = new Mock<IWindowService>();
        windows.Setup(w => w.ShowErrorAsync(It.IsAny<string>(), It.IsAny<string>())).Returns(Task.CompletedTask);
        var (tabs, vm, folder, spill) = CreateHarness(windows);
        try
        {
            var edited = await FirstTabAsync(tabs, vm);
            var control = tabs.ControlForTests(edited)!;
            control.State.Editor.Text = "var unsaved = 1;";
            await AddTabsAsync(tabs, vm, 4);
            spill.FailReads = true;

            vm.ActiveTab = edited;
            await TestWait.WhileAsync(() => windows.Invocations.Count(i => i.Method.Name == nameof(IWindowService.ShowErrorAsync)) == 0);

            windows.Verify(w => w.ShowErrorAsync("Tab Not Loaded", It.IsAny<string>()), Times.Once);
            Assert.False(tabs.IsLoadedForTests(edited));
            Assert.Throws<IOException>(() => control.WriteFile(Path.Combine(folder, "out.inv")));
            Assert.Throws<InvalidOperationException>(() => edited.CaptureRecovery!());
            Assert.True(control.State.Editor.IsReadOnly);

            spill.FailReads = false;
            await SelectAsync(tabs, vm, vm.Tabs[1]);
            await SelectAsync(tabs, vm, edited);
            Assert.Equal("var unsaved = 1;", control.State.Editor.Text); // the next try works
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task OnlyTheTabShown_Should_ColourItsText()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var first = await FirstTabAsync(tabs, vm);
            var firstHighlighting = await WaitForHighlightingAsync(first);

            await AddTabAsync(tabs, vm);
            var secondHighlighting = await WaitForHighlightingAsync(vm.Tabs[1]);

            Assert.True(firstHighlighting.IsFrozen);
            Assert.False(secondHighlighting.IsFrozen);

            await SelectAsync(tabs, vm, first);

            Assert.False(firstHighlighting.IsFrozen);
            Assert.True(secondHighlighting.IsFrozen);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }

        async Task<Installation> WaitForHighlightingAsync(EditorTabItemViewModel tab)
        {
            var control = tabs.ControlForTests(tab);
            Assert.NotNull(control);
            var editor = control.State.Editor;
            if (editor.TextMateInstallation is { } installed) return installed;

            // Creating the tab's control does not attach its editor. The production attachment
            // handler installs TextMate before this handler runs.
            var attached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnAttached(object? sender, VisualTreeAttachmentEventArgs args) => attached.TrySetResult();

            editor.AttachedToVisualTree += OnAttached;
            try
            {
                await attached.Task.WaitAsync(TestWait.DefaultTimeout, TestContext.Current.CancellationToken);
                return Assert.IsType<Installation>(editor.TextMateInstallation);
            }
            finally { editor.AttachedToVisualTree -= OnAttached; }
        }
    }

    // A saved script on disk that is edited, and then released by opening more tabs.
    private static async Task<EditorTabItemViewModel> ReleasedEditedFileAsync(
        EditorTabsControl tabs, MainWindowViewModel vm, string folder)
    {
        var path = Path.Combine(folder, "A.inv");
        File.WriteAllText(path, Script("var a = 1;\n"));
        vm.OpenTab(path);
        await tabs.TabsReadyForTests();
        var file = vm.Tabs[0];
        tabs.ControlForTests(file)!.State.Editor.Text = "var edited = 3;\n";
        await AddTabsAsync(tabs, vm, 4);
        Assert.False(tabs.IsLoadedForTests(file));
        return file;
    }

    [AvaloniaFact]
    public async Task SaveAs_OfAReleasedEditedTab_Should_WriteItsText_NotAnEmptyEditor()
    {
        var windows = new Mock<IWindowService>();
        var (tabs, vm, folder, _) = CreateHarness(windows);
        try
        {
            var file = await ReleasedEditedFileAsync(tabs, vm, folder);
            var target = Path.Combine(folder, "B.inv");
            windows.Setup(w => w.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(target);

            await file.SaveAsCommand.Execute();

            Assert.Contains("var edited = 3;", File.ReadAllText(target));
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task Duplicate_OfAReleasedEditedTab_Should_WriteItsText_NotAnEmptyEditor()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var file = await ReleasedEditedFileAsync(tabs, vm, folder);
            var copy = Path.Combine(folder, "A copy.inv");

            file.DuplicateCommand.Execute().Subscribe();
            await TestWait.WhileAsync(() => !File.Exists(copy));

            Assert.Contains("var edited = 3;", File.ReadAllText(copy));
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task TheOutputOfARun_Should_WaitInTheFolderOfThatRun_NotInTheSpill()
    {
        var folder = Directory.CreateTempSubdirectory("Invoklet-residency-test").FullName;
        var runFolder = Path.Combine(folder, "run");
        var cache = new Mock<IBuildCacheService>();
        cache.Setup(c => c.EnsureOutputDirectory(It.IsAny<string>(), It.IsAny<string>())).Returns(runFolder);
        var (tabs, vm, _, spill) = CreateHarness(buildCache: cache, folder: folder);
        try
        {
            var path = Path.Combine(folder, "A.inv");
            File.WriteAllText(path, Script("var a = 1;\n"));
            vm.OpenTab(path);
            await tabs.TabsReadyForTests();
            var file = vm.Tabs[0];
            var output = tabs.ControlForTests(file)!.State.Output;
            output.Append("<div>result 42</div>");

            await AddTabsAsync(tabs, vm, 4);

            Assert.True(File.Exists(Path.Combine(runFolder, "run-output.json")));
            Assert.Null(spill.TryRead(file.RecoveryId)!.Output);
            Assert.Equal("", output.Content);

            await SelectAsync(tabs, vm, file);

            Assert.Equal("<div>result 42</div>", output.Content);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    private static async Task<(string RunFolder, EditorTabsControl Tabs, MainWindowViewModel Vm, FlakySpill Spill, EditorsTabItemControl Control)> OpenSavedTabWithOutputAsync(
        string folder, Mock<IBuildCacheService> cache)
    {
        var (tabs, vm, _, spill) = CreateHarness(buildCache: cache, folder: folder);
        var path = Path.Combine(folder, "A.inv");
        File.WriteAllText(path, Script("var a = 1;\n"));
        vm.OpenTab(path);
        await tabs.TabsReadyForTests();
        var control = tabs.ControlForTests(vm.Tabs[0])!;
        control.State.Output.Append("<div>old</div>");
        return (Path.Combine(folder, "run"), tabs, vm, spill, control);
    }

    // The write of a release is behind a slow disk: a run that ends meanwhile asks for its output to be written, which does not wait for it,
    // and, written after it, is the one that stays on disk (an older output is never written after a newer one).
    [AvaloniaFact]
    public async Task AReleaseWritingAnOlderOutput_Should_NotReplaceTheOutputOfARunThatEndedMeanwhile_NorHoldTheWindow()
    {
        var folder = Directory.CreateTempSubdirectory("Invoklet-residency-test").FullName;
        var cache = new Mock<IBuildCacheService>();
        cache.Setup(c => c.EnsureOutputDirectory(It.IsAny<string>(), It.IsAny<string>())).Returns(Path.Combine(folder, "run"));
        var (runFolder, tabs, vm, spill, control) = await OpenSavedTabWithOutputAsync(folder, cache);
        try
        {
            await AddTabsAsync(tabs, vm, 2);
            spill.WritesWait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            // The fourth tab makes this one the one to give up; its write waits at the disk.
            var count = vm.Tabs.Count;
            vm.NewMdRunFile();
            await tabs.TabsReadyForTests();
            await spill.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            // A run produced output and ended: its output is asked to be written, and the window goes on while the write waits.
            control.State.Output.Append("<div>new</div>");
            var saving = control.SaveRunOutputForTests();
            var dispatched = false;
            await Dispatcher.UIThread.InvokeAsync(() => dispatched = true);
            Assert.True(dispatched);
            Assert.False(saving.IsCompleted);

            spill.WritesWait.TrySetResult();
            await saving.WaitAsync(TimeSpan.FromSeconds(30));
            await tabs.IdleForTests();

            Assert.Equal("<div>old</div><div>new</div>", RunOutputFile.TryLoad(runFolder)!.Content);
            Assert.False(control.IsContentReleased);
            Assert.Equal("<div>old</div><div>new</div>", control.State.Output.Content);
        }
        finally { spill.WritesWait?.TrySetResult(); tabs.Dispose(); Directory.Delete(folder, true); }
    }

    // Two running Invoklets opened one script while the index was locked: the second entered its folder, the tab of the first still had its own. The
    // tab goes over to the index's folder when its run ends, so that opening the script again finds the output.
    [AvaloniaFact]
    public async Task ATabWhoseFolderTheIndexNoLongerHas_Should_KeepItsOutputInTheFolderOfTheIndex()
    {
        var folder = Directory.CreateTempSubdirectory("Invoklet-residency-test").FullName;
        var local = Path.Combine(folder, "local");
        var shared = Path.Combine(folder, "shared");
        var current = local;
        var cache = new Mock<IBuildCacheService>();
        cache.Setup(c => c.EnsureOutputDirectory(It.IsAny<string>(), It.IsAny<string>())).Returns(() => current);
        var (_, tabs, _, _, control) = await OpenSavedTabWithOutputAsync(folder, cache);
        try
        {
            Assert.Equal(local, control.State.OutputDirectory);
            current = shared; // the other instance entered its folder, and this one has read the index again

            await control.SaveRunOutputForTests();

            Assert.Equal(shared, control.State.OutputDirectory);
            Assert.Equal("<div>old</div>", RunOutputFile.TryLoad(shared)!.Content);
            Assert.Null(RunOutputFile.TryLoad(local));
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    // Not keeping the output: what an earlier run left in the folder goes at the end of a run, and what the tab shows stays.
    [AvaloniaFact]
    public async Task ARunEndingWithoutKeepingTheOutput_Should_TakeItOffTheDiskAndLeaveItOnScreen()
    {
        var folder = Directory.CreateTempSubdirectory("Invoklet-residency-test").FullName;
        var output = Path.Combine(folder, "output");
        var cache = new Mock<IBuildCacheService>();
        cache.Setup(c => c.EnsureOutputDirectory(It.IsAny<string>(), It.IsAny<string>())).Returns(output);
        var (_, tabs, _, _, control) = await OpenSavedTabWithOutputAsync(folder, cache);
        try
        {
            RunOutputFile.Save(output, new TabOutputState("<div>old</div>", false, new Dictionary<string, string>()));
            control.ResultsKeepCheckBox.IsChecked = false;

            await control.SaveRunOutputForTests();

            Assert.Null(RunOutputFile.TryLoad(output));
            Assert.Contains("old", control.State.Output.Content);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    // The index changed after the run ended (the other instance entered its folder): the release, with no new run and no Save As, writes the output
    // where the index says, so that opening the script again finds it.
    [AvaloniaFact]
    public async Task AReleaseAfterTheIndexChanged_Should_WriteTheOutputInTheFolderOfTheIndex()
    {
        var folder = Directory.CreateTempSubdirectory("Invoklet-residency-test").FullName;
        var local = Path.Combine(folder, "local");
        var shared = Path.Combine(folder, "shared");
        var current = local;
        var cache = new Mock<IBuildCacheService>();
        cache.Setup(c => c.EnsureOutputDirectory(It.IsAny<string>(), It.IsAny<string>())).Returns(() => current);
        var (_, tabs, vm, _, control) = await OpenSavedTabWithOutputAsync(folder, cache);
        try
        {
            current = shared;

            await AddTabsAsync(tabs, vm, 3);

            Assert.True(control.IsContentReleased);
            Assert.Equal("<div>old</div>", RunOutputFile.TryLoad(shared)!.Content);
            Assert.Null(RunOutputFile.TryLoad(local));
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    // Closing waits for the output that is not written yet, for as long as it is given, and does not hold the window.
    [AvaloniaFact]
    public async Task FlushingTheOutputWrites_Should_WaitForThemWithoutHoldingTheWindow_AndGiveUpAfterTheLimit()
    {
        var folder = Directory.CreateTempSubdirectory("Invoklet-residency-test").FullName;
        var cache = new Mock<IBuildCacheService>();
        cache.Setup(c => c.EnsureOutputDirectory(It.IsAny<string>(), It.IsAny<string>())).Returns(Path.Combine(folder, "run"));
        var (runFolder, tabs, _, _, control) = await OpenSavedTabWithOutputAsync(folder, cache);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Assert.True(await tabs.FlushOutputWritesAsync(TimeSpan.FromSeconds(5))); // nothing is pending
            _ = control.HoldOutputQueueForTests(gate.Task); // a slow disk
            _ = control.SaveRunOutputForTests();
            Assert.True(tabs.HasPendingOutputWrites());

            Assert.False(await tabs.FlushOutputWritesAsync(TimeSpan.Zero)); // given up after the limit
            var flushing = tabs.FlushOutputWritesAsync(TimeSpan.FromSeconds(30));
            var dispatched = false;
            await Dispatcher.UIThread.InvokeAsync(() => dispatched = true);
            Assert.True(dispatched);
            Assert.False(flushing.IsCompleted);

            gate.TrySetResult();
            Assert.True(await flushing);
            Assert.False(tabs.HasPendingOutputWrites());
            Assert.Equal("<div>old</div>", RunOutputFile.TryLoad(runFolder)!.Content);
        }
        finally { gate.TrySetResult(); tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task ATabOpenedAgain_Should_ShowTheOutputOfTheLastRunOfItsScript()
    {
        var folder = Directory.CreateTempSubdirectory("Invoklet-residency-test").FullName;
        var runFolder = Path.Combine(folder, "run");
        RunOutputFile.Save(runFolder, new TabOutputState("<div>old run</div>", true, new Dictionary<string, string>()));
        var cache = new Mock<IBuildCacheService>();
        cache.Setup(c => c.EnsureOutputDirectory(It.IsAny<string>(), It.IsAny<string>())).Returns(runFolder);
        var (tabs, vm, _, _) = CreateHarness(buildCache: cache, folder: folder);
        try
        {
            var path = Path.Combine(folder, "A.inv");
            File.WriteAllText(path, Script("var a = 1;\n"));
            vm.OpenTab(path);
            await tabs.TabsReadyForTests();

            var state = tabs.ControlForTests(vm.Tabs[0])!.State;

            Assert.Equal("<div>old run</div>", state.Output.Content);
            Assert.True(vm.Tabs[0].HadRunError);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task ASavedTabWhoseFileIsGone_Should_KeepItsTextAsUnsaved_WhenSelectedAgain()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var path = Path.Combine(folder, "A.inv");
            File.WriteAllText(path, Script("var a = 1;\n"));
            vm.OpenTab(path);
            await tabs.TabsReadyForTests();
            var file = vm.Tabs[0];
            var text = EditorText(tabs, file);
            await AddTabsAsync(tabs, vm, 4);
            Assert.False(tabs.IsLoadedForTests(file));
            File.Delete(path);

            await SelectAsync(tabs, vm, file);

            Assert.Equal(text, EditorText(tabs, file)); // not an empty editor
            Assert.True(file.IsDirty); // and no longer the file's
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task AskedTwiceWhileItIsBeingRead_Should_RestoreOnce()
    {
        var (tabs, vm, folder, _) = CreateHarness();
        try
        {
            var edited = await FirstTabAsync(tabs, vm);
            tabs.ControlForTests(edited)!.State.Editor.Text = "var unsaved = 1;";
            await AddTabsAsync(tabs, vm, 4);
            var control = tabs.ControlForTests(edited)!;
            Assert.True(control.IsContentReleased);

            var first = control.TryRestoreContentAsync();
            var second = control.TryRestoreContentAsync();

            Assert.Same(first, second);
            Assert.True(await first);
            Assert.Equal("var unsaved = 1;", control.State.Editor.Text);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    // The text is written off the UI thread: while the disk is slow the tab is still there, and is let go of only if nothing needed it meanwhile.
    private static async Task<(EditorTabItemViewModel First, EditorsTabItemControl Control)> OpenThreeThenAFourthAsync(
        EditorTabsControl tabs, MainWindowViewModel vm, FlakySpill spill)
    {
        var first = await FirstTabAsync(tabs, vm);
        await AddTabsAsync(tabs, vm, 2);
        var control = tabs.ControlForTests(first)!;
        control.State.Editor.Text = "var first = 1;";
        spill.WritesWait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // The fourth tab makes the first one the one to give up; its write waits.
        var count = vm.Tabs.Count;
        vm.NewMdRunFile();
        await tabs.TabsReadyForTests();
        return (first, control);
    }

    [AvaloniaFact]
    public async Task ATabWhoseTextIsBeingWritten_Should_StayUsableAndBeReleasedWhenTheWriteIsDone()
    {
        var (tabs, vm, folder, spill) = CreateHarness();
        try
        {
            var (first, control) = await OpenThreeThenAFourthAsync(tabs, vm, spill);

            // The UI thread is free (this test runs on it) and the tab still has its text while the write waits.
            await spill.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.False(control.IsContentReleased);
            Assert.Equal("var first = 1;", control.State.Editor.Text);
            spill.WritesWait!.TrySetResult();
            await tabs.IdleForTests();

            Assert.True(control.IsContentReleased);
            Assert.False(tabs.IsLoadedForTests(first));
        }
        finally { spill.WritesWait?.TrySetResult(); tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task ATabEditedWhileItsTextIsBeingWritten_Should_KeepTheNewText()
    {
        var (tabs, vm, folder, spill) = CreateHarness();
        try
        {
            var (first, control) = await OpenThreeThenAFourthAsync(tabs, vm, spill);

            control.State.Editor.Text = "var edited = 2;";
            spill.WritesWait!.TrySetResult();
            await tabs.IdleForTests();

            Assert.False(control.IsContentReleased);
            Assert.True(tabs.IsLoadedForTests(first));
            Assert.Equal("var edited = 2;", control.State.Editor.Text);
        }
        finally { spill.WritesWait?.TrySetResult(); tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task ATabSelectedWhileItsTextIsBeingWritten_Should_KeepItsText()
    {
        var (tabs, vm, folder, spill) = CreateHarness();
        try
        {
            var (first, control) = await OpenThreeThenAFourthAsync(tabs, vm, spill);

            vm.ActiveTab = first;
            spill.WritesWait!.TrySetResult();
            await tabs.IdleForTests();

            Assert.False(control.IsContentReleased);
            Assert.Equal("var first = 1;", control.State.Editor.Text);
        }
        finally { spill.WritesWait?.TrySetResult(); tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task AWriteThatFails_Should_LeaveTheTabWithItsText()
    {
        var (tabs, vm, folder, spill) = CreateHarness();
        try
        {
            spill.FailWrites = true;
            var first = await FirstTabAsync(tabs, vm);
            tabs.ControlForTests(first)!.State.Editor.Text = "var kept = 3;";

            await AddTabsAsync(tabs, vm, 4);

            var control = tabs.ControlForTests(first)!;
            Assert.False(control.IsContentReleased);
            Assert.Equal("var kept = 3;", control.State.Editor.Text);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task TheOutputOfAnUnsavedTab_Should_GoToTheSpill_AndComeBackInTheSession()
    {
        var (tabs, vm, folder, spill) = CreateHarness(); // no build folder, as an unsaved script has none
        try
        {
            var untitled = await FirstTabAsync(tabs, vm);
            var output = tabs.ControlForTests(untitled)!.State.Output;
            output.Append("<div>untitled output</div>");

            await AddTabsAsync(tabs, vm, 4);

            Assert.Equal("", output.Content);
            Assert.Equal("<div>untitled output</div>", spill.TryRead(untitled.RecoveryId)!.Output!.Content);

            await SelectAsync(tabs, vm, untitled);

            Assert.Equal("<div>untitled output</div>", output.Content);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public async Task SaveAs_Should_MoveTheRunFolder_SoTheOldFileKeepsOnlyItsOwnOutput()
    {
        var folder = Directory.CreateTempSubdirectory("Invoklet-residency-test").FullName;
        var cache = new Mock<IBuildCacheService>();
        cache.Setup(c => c.EnsureOutputDirectory(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string path, string _) => Path.Combine(folder, "run-" + Path.GetFileNameWithoutExtension(path)));
        var windows = new Mock<IWindowService>();
        var (tabs, vm, _, _) = CreateHarness(windows, cache, folder);
        try
        {
            var path = Path.Combine(folder, "A.inv");
            File.WriteAllText(path, Script("var a = 1;\n"));
            vm.OpenTab(path);
            await tabs.TabsReadyForTests();
            var file = vm.Tabs[0];
            var control = tabs.ControlForTests(file)!;
            control.State.Output.Append("<div>run of A</div>");
            await AddTabsAsync(tabs, vm, 4); // releasing the content keeps the output in A's folder
            await SelectAsync(tabs, vm, file);
            var runOfA = Path.Combine(folder, "run-A");
            Assert.Equal("<div>run of A</div>", RunOutputFile.TryLoad(runOfA)!.Content);

            windows.Setup(w => w.ShowSaveFileDialogAsync(It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(Path.Combine(folder, "B.inv"));
            await file.SaveAsCommand.Execute();
            control.State.Output.Append("<div>run of B</div>");
            await AddTabsAsync(tabs, vm, 4);

            Assert.Equal("<div>run of A</div>", RunOutputFile.TryLoad(runOfA)!.Content); // untouched by B
            Assert.Contains("run of B", RunOutputFile.TryLoad(Path.Combine(folder, "run-B"))!.Content);
        }
        finally { tabs.Dispose(); Directory.Delete(folder, true); }
    }
}
