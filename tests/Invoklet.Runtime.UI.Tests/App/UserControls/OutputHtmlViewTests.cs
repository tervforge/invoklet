using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Invoklet.Avalonia.Themes;
using Invoklet.UserControls;
using Invoklet.UserControls.Models;
using TervForge.HtmlRenderer;
using TervForge.HtmlRenderer.Avalonia;
using TervForge.HtmlRenderer.HtmlParser;
using TervForge.HtmlRenderer.HtmlParser.Dom;
using TervForge.HtmlRenderer.HtmlParser.Io;
using Xunit;

namespace Invoklet.Runtime.UI.Tests.App.UserControls;

// The <html><head><style>...</style></head><body>...</body></html> assembly used to
// live in EditorTabItemControl.UpdateOutputUi, directly against a bare HtmlPanel x:Name="OutputHtml"
// declared in its own .axaml — moved into this dedicated control, which now binds to an
// OutputHtmlViewModel (DataContext) rather than being pushed content through an imperative
// SetContent(css, content) call.
// Why: Css changes once at startup/theme switch, Content on every output line, and a single method
// taking both meant every write site had to pass the (almost always unchanged) Css back in.
public class OutputHtmlViewTests
{
    [AvaloniaFact]
    public async Task Binding_Should_WrapCssAndContent_IntoAnHtmlDocument()
    {
        var (window, view) = await ShowFocusedAsync("<div>hi</div>", "body { color: red; }");
        try
        {
            Assert.Contains("<style>body { color: red; }</style>", view.RenderedHtml);
            Assert.Contains("<body><div>hi</div></body>", view.RenderedHtml);
        }
        finally
        {
            window.Close();
        }
    }

    private const string BoxedTable = """<div class="dp-label">Team</div><div class="dp-box" data-dp-node="a"><div class="dp-count">P[]</div><table class="dp-table"><thead><tr><th class="dp-th">Name</th></tr></thead><tbody><tr><td class="dp-td">Ann</td></tr></tbody></table></div>""";

    [AvaloniaFact]
    public async Task Binding_ABox_ShowsItsStripAndNoMenuOfAnOlderTable()
    {
        var (window, view) = await ShowFocusedAsync(BoxedTable);
        try
        {
            var vm = (OutputHtmlViewModel)view.DataContext!;
            var html = view.RenderedHtml;
            Assert.Contains("href=\"invoklet-box:a\"", html);
            Assert.Contains(">Team<", html);
            Assert.Contains(">P[]<", html);
            Assert.DoesNotContain("invoklet-table:", html);
            Assert.Equal(BoxedTable, vm.Content);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ShowGeneratedLabels_TurnedOff_TakesTheExpressionOutAtOnceAndKeepsTheRest()
    {
        var html = """<div class="dp-label dp-label-generated">people</div>""" + BoxedTable;
        var (window, view) = await ShowFocusedAsync(html, showGeneratedLabels: true);
        try
        {
            Assert.Contains(">people<", view.RenderedHtml);

            view.ShowGeneratedLabels = false;
            await view.Rendering;

            var displayed = view.RenderedHtml;
            Assert.DoesNotContain(">people<", displayed);
            Assert.Contains(">Team<", displayed);
            Assert.Contains(">P[]<", displayed);
            Assert.Equal(html, ((OutputHtmlViewModel)view.DataContext!).Content);
        }
        finally
        {
            window.Close();
        }
    }

    private const string OuterWithFoldedInner = """<div class="dp-box" data-dp-node="o"><div class="dp-count">P[1]</div><table class="dp-table"><thead><tr><th class="dp-th">Home</th></tr></thead><tbody><tr><td class="dp-td"><div class="dp-box" data-dp-node="i" data-dp-collapsed="1"><div class="dp-type">A</div><table class="dp-table"><thead><tr><th class="dp-th">City</th></tr></thead><tbody><tr><td class="dp-td">Oslo</td></tr></tbody></table></div></td></tr></tbody></table></div>""";

    private static async Task<(Window Window, OutputHtmlView View)> ShowFocusedAsync(
        string content, string css = "", bool showGeneratedLabels = false)
    {
        var view = new OutputHtmlView { ShowGeneratedLabels = showGeneratedLabels };
        var vm = new OutputHtmlViewModel { Css = css };
        vm.Append(content);
        view.DataContext = vm;
        var window = new Window { Width = 600, Height = 300, Content = view };
        window.Show();
        await FlushPendingApply(view);
        window.UpdateLayout();
        view.FocusResults(NavigationMethod.Tab);
        return (window, view);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CodeCopy_Should_CopyTheOriginalTextFromItsTopRightIcon(bool useKeyboard)
    {
        const string source = "  if (x < 2)\r\n    return;\r\n";
        var css = HtmlThemeStylesheet.Generate(global::Avalonia.Styling.ThemeVariant.Dark, isDark: true);
        var (window, view) = await ShowFocusedAsync(
            $"<div id=\"sample\"><pre class=\"dp-code\" data-language=\"csharp\">{WebUtility.HtmlEncode(source)}</pre></div>", css);
        try
        {
            var output = view.FindControl<HtmlLabel>("OutputHtml")!;
            var document = Assert.IsAssignableFrom<IDocument>(view.RenderedDocument);
            var link = Assert.Single(document.QuerySelectorAll("a[href]"));
            var sample = document.GetElementById("sample")!.GetBoundingClientRect();
            var bounds = link.GetBoundingClientRect();
            Assert.InRange(bounds.X, sample.Right - 26, sample.Right - 20);
            Assert.InRange(bounds.Y, sample.Top, sample.Top + 10);

            if (useKeyboard)
            {
                window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
                Assert.Equal(link.GetAttribute("href"), view.KeyboardLinkForTests);
                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            }
            else
            {
                var point = output.TranslatePoint(new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
            }
            Assert.Equal(source, await window.Clipboard!.TryGetTextAsync());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Tab_InThePanel_GoesThroughTheArrowsAndMenusInOrder()
    {
        var (window, view) = await ShowFocusedAsync(OuterWithFoldedInner);

        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Assert.Equal("invoklet-node:o", view.KeyboardLinkForTests);
        Assert.True(view.KeyboardRingShownForTests);

        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Assert.Equal("invoklet-box:o", view.KeyboardLinkForTests);

        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
        Assert.Equal("invoklet-node:o", view.KeyboardLinkForTests);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(PhysicalKey.Enter)]
    [InlineData(PhysicalKey.Space)]
    public async Task EnterOrSpace_OnAnArrow_FoldsItsTableAndStaysOnIt(PhysicalKey key)
    {
        var (window, view) = await ShowFocusedAsync(OuterWithFoldedInner);
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);

        window.KeyPressQwerty(key, RawInputModifiers.None);
        await view.Rendering;
        window.UpdateLayout();

        Assert.DoesNotContain(">Home<", view.RenderedHtml);
        Assert.Equal("invoklet-node:o", view.KeyboardLinkForTests);
        Assert.True(view.KeyboardRingShownForTests);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Enter_OnANestedArrow_OpensIt()
    {
        var (window, view) = await ShowFocusedAsync(OuterWithFoldedInner);
        Assert.DoesNotContain("Oslo", view.RenderedHtml);
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
        Assert.Equal("invoklet-node:i", view.KeyboardLinkForTests);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await view.Rendering;

        Assert.Contains("Oslo", view.RenderedHtml);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Tab_PastTheLastLink_LeavesThePanelAndHidesTheRing()
    {
        var (window, view) = await ShowFocusedAsync("<div>no tables</div>");

        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);

        Assert.Null(view.KeyboardLinkForTests);
        Assert.False(view.KeyboardRingShownForTests);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Enter_WithoutAFocusedLink_DoesNothing()
    {
        var (window, view) = await ShowFocusedAsync(OuterWithFoldedInner);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        Assert.Contains(">Home<", view.RenderedHtml);
        window.Close();
    }

    // A dump of a plain value has no box, and the setting reaches it too.
    [AvaloniaFact]
    public async Task ShowGeneratedLabels_TurnedOff_ReachesADumpWithoutABox()
    {
        var (window, view) = await ShowFocusedAsync(
            """<div class="dp-dump"><div class="dp-label dp-label-generated">answer</div><span>42</span></div>""",
            showGeneratedLabels: true);
        try
        {
            view.ShowGeneratedLabels = false;
            await view.Rendering;

            var html = view.RenderedHtml;
            Assert.DoesNotContain("answer", html);
            Assert.DoesNotContain("class=\"dp-dump\"", html);
            Assert.Contains("42", html);
        }
        finally
        {
            window.Close();
        }
    }

    // The "…" above a table is added to the page the panel shows, not to the content: the saved HTML and the
    // tables to export are read from the content, so both count the same tables.
    [AvaloniaFact]
    public async Task Binding_Should_PutAMenuLinkAboveEveryTable_ButNotInTheContent()
    {
        var (window, view) = await ShowFocusedAsync("<table><tr><td>1</td></tr></table>");
        try
        {
            Assert.Contains("href=\"invoklet-table:0\"", view.RenderedHtml);
            Assert.DoesNotContain("invoklet-table", ((OutputHtmlViewModel)view.DataContext!).Content);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ContextMenu_Should_OfferSavingTheResultsAsHtml()
    {
        var view = new OutputHtmlView();
        var saved = 0;
        view.SaveHtmlRequested += () => saved++;

        var scroll = view.FindControl<ScrollViewer>("OutputScroll")!;
        var item = Assert.Single(scroll.ContextMenu!.Items.OfType<MenuItem>(),
            item => Equals(item.Header, "Save results as HTML..."));
        item.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(1, saved);
    }

    // Follow-up after the user tried this live: a script dumping hundreds of lines in a tight loop
    // sets Content once per line (EditorTabItemControl.AppendOutput), and applying every single
    // change synchronously froze the UI thread. The view now coalesces — it only records that
    // *something* changed and applies at most once per burst.
    [AvaloniaFact]
    public async Task ContentChanges_Should_CoalesceManyRapidUpdates_IntoASingleApply()
    {
        var (window, view) = await ShowFocusedAsync("");
        try
        {
            var vm = (OutputHtmlViewModel)view.DataContext!;
            var initialApplyCount = view.ApplyCount;
            for (var i = 0; i < 1000; i++)
                vm.Append($"<div>{i}</div>");
            await FlushPendingApply(view);

            Assert.Equal(initialApplyCount + 1, view.ApplyCount);
            var html = view.RenderedHtml;
            Assert.Contains("<body><div>0</div>", html);
            Assert.Contains("<div>999</div></body>", html);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Results_Should_RenderOnlyWhileAttached_AndCatchUpWhenReattached()
    {
        var vm = new OutputHtmlViewModel();
        vm.Append("<div>restored output</div>");
        var view = new OutputHtmlView { DataContext = vm };
        await FlushPendingApply(view);
        Assert.Null(view.RenderedDocument);

        var host = new ContentControl { Content = view };
        var window = new Window { Content = host };
        window.Show();
        try
        {
            await FlushPendingApply(view);
            Assert.Contains("restored output", view.RenderedHtml);

            host.Content = null;
            vm.Append("<div>while-detached</div>");
            await FlushPendingApply(view);

            Assert.Null(view.RenderedDocument);
            host.Content = view;
            await FlushPendingApply(view);

            Assert.Contains("while-detached", view.RenderedHtml);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Clear_AfterDisplayingResults_DropsTheOldDocumentBeforeTheNextRun()
    {
        var (window, view) = await ShowFocusedAsync("<div>old output</div>");
        try
        {
            var old = Assert.IsAssignableFrom<IDocument>(view.RenderedDocument);
            var model = (OutputHtmlViewModel)view.DataContext!;

            model.Clear();
            await FlushPendingApply(view);

            Assert.Null(view.RenderedDocument);

            model.Append("<div>new output</div>");
            await FlushPendingApply(view);

            Assert.NotSame(old, view.RenderedDocument);
            Assert.Contains("new output", view.RenderedHtml);
            Assert.DoesNotContain("old output", view.RenderedHtml);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Release_WhileStillAttached_DropsTheDocumentAndStopsRenderingUpdates()
    {
        var (window, view) = await ShowFocusedAsync("<div>old output</div>");
        try
        {
            var model = (OutputHtmlViewModel)view.DataContext!;
            model.Append("<div>queued output</div>");

            view.Release();
            await FlushPendingApply(view);

            Assert.Null(view.DataContext);
            Assert.Null(view.RenderedDocument);
            Assert.Null(view.FindControl<HtmlLabel>("OutputHtml")!.Document);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AppendingATable_Should_PreserveThePreviousTableAndBothActions(bool previousTableSelected)
    {
        var (window, view) = await ShowFocusedAsync(BoxedTable);
        try
        {
            var vm = (OutputHtmlViewModel)view.DataContext!;
            var secondTable = BoxedTable.Replace("data-dp-node=\"a\"", "data-dp-node=\"b\"", StringComparison.Ordinal)
                .Replace("Ann", "Ben", StringComparison.Ordinal);
            if (previousTableSelected) view.SelectAllResults();

            vm.Append(secondTable);
            await FlushPendingApply(view);

            var document = Assert.IsAssignableFrom<IDocument>(view.RenderedDocument);
            Assert.Equal(new[] { "Ann", "Ben" }, document.QuerySelectorAll("td.dp-td").Select(cell => cell.TextContent));
            Assert.NotNull(document.QuerySelector("a[href='invoklet-box:a']"));
            Assert.NotNull(document.QuerySelector("a[href='invoklet-box:b']"));
            if (previousTableSelected)
                Assert.Contains("Ann", view.FindControl<HtmlLabel>("OutputHtml")!.SelectedText);
        }
        finally
        {
            window.Close();
        }
    }

    // Live bug report: no auto-scroll during streaming output — worse than just "not
    // following", HtmlPanel's own TextProperty change handler resets scroll to (0,0) on every single
    // apply, so a long script's output actually snapped back to the TOP each time a new line arrived.
    // A small, fixed-size host is required so the content (deliberately made taller than the
    // viewport) actually needs scrolling — ScrollToEnd is a no-op while the vertical scrollbar isn't
    // Visible, exactly like the real "output shorter than the panel" case correctly not scrolling.
    [AvaloniaFact]
    public async Task Should_ScrollToTheBottom_AsNewOutputStreamsIn()
    {
        var view = new OutputHtmlView();
        var vm = new OutputHtmlViewModel();
        var host = new ContentControl { Content = view, Width = 200, Height = 100 };
        var window = new Window { Content = host, Width = 200, Height = 100 };
        window.Show();

        view.DataContext = vm;
        for (var i = 0; i < 50; i++)
            vm.Append($"""<div style="height:20px">{i}</div>""");
        await FlushPendingApply(view);
        window.UpdateLayout(); // force the layout pass LayoutUpdated (and so ScrollToEnd) waits for

        Assert.True(view.ScrollOffsetForTests.Y > 0, $"expected to be scrolled down, was {view.ScrollOffsetForTests}");
    }

    // Regression guard for the guard itself: content that fits within the viewport has no scrollbar
    // to move — ScrollToEnd must recognize that and do nothing, not e.g. throw or scroll to some
    // meaningless "Maximum" of an invisible/zero-range scrollbar.
    [AvaloniaFact]
    public async Task Should_NotScroll_WhenOutputFitsEntirelyWithinTheViewport()
    {
        var view = new OutputHtmlView();
        var vm = new OutputHtmlViewModel();
        var host = new ContentControl { Content = view, Width = 200, Height = 100 };
        var window = new Window { Content = host, Width = 200, Height = 100 };
        window.Show();

        view.DataContext = vm;
        vm.Append("<div>short</div>");
        await FlushPendingApply(view);
        window.UpdateLayout();

        Assert.Equal(0, view.ScrollOffsetForTests.Y);
    }

    // The page is laid out before it is shown, at the width of the panel then: a narrower panel lays it out again.
    [AvaloniaFact]
    public async Task NarrowerPanel_Should_WrapTheTextAgain()
    {
        var view = new OutputHtmlView();
        var vm = new OutputHtmlViewModel();
        var host = new ContentControl { Content = view, Width = 600, Height = 100 };
        var window = new Window { Content = host, Width = 600, Height = 100 };
        window.Show();
        view.DataContext = vm;
        vm.Append($"<div>{string.Join(' ', Enumerable.Repeat("word", 100))}</div>");
        await FlushPendingApply(view);
        window.UpdateLayout();
        var scroll = view.FindControl<ScrollViewer>("OutputScroll")!;
        var wide = scroll.Extent.Height;

        host.Width = 300;
        window.UpdateLayout();
        await FlushPendingApply(view);
        window.UpdateLayout();

        Assert.True(scroll.Extent.Height > wide * 1.5, $"expected the text to wrap into more lines: {wide} -> {scroll.Extent.Height}");
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LongOutput_Should_RespectTheWrapSetting(bool wrap)
    {
        var css = HtmlThemeStylesheet.Generate(global::Avalonia.Styling.ThemeVariant.Dark, isDark: true, wrapLongLines: wrap);
        var (window, view) = await ShowFocusedAsync($"<div class=\"out\">{new string('x', 180)}</div>", css);
        try
        {
            var scroll = view.FindControl<ScrollViewer>("OutputScroll")!;
            Assert.Equal(!wrap, scroll.Extent.Width > scroll.Viewport.Width);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task AppendingWideOutput_Should_KeepTheSelectionAndExtendHorizontalScrolling()
    {
        var css = HtmlThemeStylesheet.Generate(global::Avalonia.Styling.ThemeVariant.Dark, isDark: true, wrapLongLines: false);
        var (window, view) = await ShowFocusedAsync("""<div class="out">Selected result</div>""", css);
        try
        {
            view.SelectAllResults();
            var model = (OutputHtmlViewModel)view.DataContext!;

            model.Append($"""<div class="out">{new string('w', 180)}</div>""");
            await FlushPendingApply(view);
            window.UpdateLayout();

            var output = view.FindControl<HtmlLabel>("OutputHtml")!;
            Assert.Contains("Selected result", output.SelectedText);
            var scroll = view.FindControl<ScrollViewer>("OutputScroll")!;
            Assert.True(scroll.Extent.Width > scroll.Viewport.Width);
        }
        finally
        {
            window.Close();
        }
    }

    // A script writing many results grows the page: the new results are appended to the page shown
    // and laid out without the ones before them, instead of laying out the whole page again.
    [AvaloniaFact]
    public async Task AppendedOutput_Should_GrowThePageShown()
    {
        var (window, view) = await ShowFocusedAsync("""<div class="out">first</div>""");
        try
        {
            var document = view.RenderedDocument;
            var scroll = view.FindControl<ScrollViewer>("OutputScroll")!;
            var height = scroll.Extent.Height;
            var model = (OutputHtmlViewModel)view.DataContext!;

            model.Append(string.Concat(Enumerable.Range(0, 100).Select(i => $"""<div class="out">line {i}</div>""")));
            await FlushPendingApply(view);
            window.UpdateLayout();

            Assert.Same(document, view.RenderedDocument);
            Assert.Contains("line 99", view.RenderedHtml);
            Assert.True(scroll.Extent.Height > height + 500);
        }
        finally
        {
            window.Close();
        }
    }

    // Output appended after markup left open goes inside it, as it would in the whole page parsed at once.
    [AvaloniaTheory]
    [InlineData("""<div class="out">closed</div>""", "<body><div class=\"out\">closed</div><p>next</p></body>")]
    [InlineData("""<div class="out">open""", "<body><div class=\"out\">open<p>next</p></div></body>")]
    public async Task AppendedOutput_Should_ParseAsPartOfTheWholePage(string first, string expected)
    {
        var (window, view) = await ShowFocusedAsync(first);
        try
        {
            ((OutputHtmlViewModel)view.DataContext!).Append("<p>next</p>");
            await FlushPendingApply(view);

            Assert.Contains(expected, view.RenderedHtml);
        }
        finally
        {
            window.Close();
        }
    }

    // Output that cannot be laid out on its own (here a float, after two slices that can) is not left in the page shown:
    // the whole page is laid out instead, with every node once.
    [AvaloniaFact]
    public async Task AppendedOutputThatCannotBeLaidOutAlone_Should_AppearOnce()
    {
        var (window, view) = await ShowFocusedAsync("""<div class="out">first</div>""");
        try
        {
            ((OutputHtmlViewModel)view.DataContext!).Append(
                string.Concat(Enumerable.Range(0, 40).Select(i => $"""<div class="out">line {i}</div>""")) +
                """<div class="out" style="float:left">floated</div>""");
            await FlushPendingApply(view);

            var html = view.RenderedHtml;
            Assert.NotNull(html);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, ">line 39<"));
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, ">floated<"));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ResultsDocument_Should_UseInlineContentWithoutAResourceLoader()
    {
        var (window, view) = await ShowFocusedAsync("<div id=\"first\" style=\"color:green\">Result</div>");
        try
        {
            var document = Assert.IsAssignableFrom<IDocument>(view.RenderedDocument);
            Assert.Equal("Result", document.GetElementById("first")!.TextContent);
            Assert.Null(document.Context.GetService<IDocumentLoader>());
        }
        finally
        {
            window.Close();
        }
    }

    // The real apply runs at Background dispatcher priority — awaiting a no-op posted at the same
    // priority guarantees anything queued ahead of it (i.e. the pending apply) has already run,
    // without depending on a specific "flush the queue" API.
    internal static async Task FlushPendingApply(OutputHtmlView view)
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        await view.Rendering;
    }
}
