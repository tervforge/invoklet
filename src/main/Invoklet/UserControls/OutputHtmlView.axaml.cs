using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Invoklet.Services;
using Invoklet.UserControls.Models;
using TervForge.HtmlRenderer;
using TervForge.HtmlRenderer.Avalonia;
using TervForge.HtmlRenderer.CssParser;
using TervForge.HtmlRenderer.HtmlParser;
using TervForge.HtmlRenderer.HtmlParser.Dom;
using TextMateSharp.Themes;

namespace Invoklet.UserControls;

public partial class OutputHtmlView : UserControl
{
    private OutputHtmlViewModel? _boundModel;
    private bool _applyScheduled;
    private bool _resizePending;
    private bool _modelChangedWhileRendering;
    private bool _scrollToEndPending;
    private IDocument? _document;
    // The page the document holds, and whether its markup ended with every element closed.
    private (ResultsPage Page, bool EndsClosed)? _shownPage;
    private const string EndMark = "invoklet-end";
    // Top-level output nodes laid out on the UI thread at a time when output is appended (about a few ms each).
    private const int AppendedNodesPerSlice = 16;
    private CancellationTokenSource? _renderCancellation;
    private Vector? _scrollToRestore;
    private double _viewportWidth;
    private IRawTheme? _editorTheme;

    internal void SetEditorTheme(IRawTheme? theme)
    {
        if (ReferenceEquals(_editorTheme, theme)) return;
        _editorTheme = theme;
        ScheduleApply();
    }

    public OutputHtmlView()
    {
        InitializeComponent();

        LayoutUpdated += (_, _) =>
        {
            if (_scrollToRestore is { } offset)
            {
                _scrollToRestore = null;
                OutputScroll.Offset = offset;
            }
            else if (_scrollToEndPending)
            {
                _scrollToEndPending = false;
                OutputScroll.ScrollToEnd();
            }
            PlaceFocusRing(false);
        };
        OutputScroll.ScrollChanged += (_, _) =>
        {
            OutputHtml.MinHeight = OutputScroll.Viewport.Height;
            if (_document is not null && _renderCancellation is null && DocumentViewport().Width != _viewportWidth)
            {
                _resizePending = true;
                ScheduleApply();
            }
            PlaceFocusRing(false);
        };

        OutputHtml.LinkClicked += OnLinkClicked;
        OutputHtml.AddHandler(KeyDownEvent, OnKeyDownInPanel, RoutingStrategies.Tunnel);
        OutputHtml.AddHandler(PointerPressedEvent, BeginSelectionAtPageEdge, RoutingStrategies.Tunnel);
        OutputHtml.AddHandler(PointerMovedEvent, ExtendSelectionAtPageEdge, RoutingStrategies.Tunnel);
        OutputHtml.AddHandler(PointerReleasedEvent, EndSelectionAtPageEdge, RoutingStrategies.Tunnel);
        OutputHtml.PointerCaptureLost += (_, e) =>
        {
            if (ReferenceEquals(e.Source, OutputHtml)) _document?.Context.GetDomHarness().EndTextSelection();
        };
        OutputHtml.LostFocus += (_, _) => KeyboardFocusRing.IsVisible = false;
        OutputHtml.GotFocus += (_, _) => PlaceFocusRing(false);
        OutputScroll.ContextMenu!.Opening += (_, _) => CopyResultsItem.IsEnabled = !string.IsNullOrEmpty(OutputHtml.SelectedText);

        DataContextChanged += (_, _) => Rebind();
        // Switching tabs can detach Results while the script still produces output.
        AttachedToVisualTree += (_, _) => Rebind();
        DetachedFromVisualTree += (_, _) =>
        {
            Unbind();
            ClearDocument();
        };
    }

    internal void Release()
    {
        Unbind();
        DataContext = null;
        ClearDocument();
        _toggledBoxes.Clear();
        _keyboardLink = null;
    }

    private void Rebind()
    {
        var vm = this.IsAttachedToVisualTree() ? DataContext as OutputHtmlViewModel : null;
        if (ReferenceEquals(_boundModel, vm)) return;

        Unbind();
        ClearDocument();

        if (vm is null) return;

        _boundModel = vm;
        vm.PropertyChanged += OnModelPropertyChanged;

        ScheduleApply();
    }

    private void Unbind()
    {
        if (_boundModel is not null) _boundModel.PropertyChanged -= OnModelPropertyChanged;
        _boundModel = null;
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        _resizePending = false;
        ScheduleApply();
    }

    // Read the accumulated markup once per burst of script output.
    private void ScheduleApply()
    {
        if (_boundModel is null || _applyScheduled) return;
        _applyScheduled = true;
        Dispatcher.Post(ApplyPendingContent, DispatcherPriority.Background);
    }

    private void ApplyPendingContent()
    {
        _applyScheduled = false;
        var keepPosition = _resizePending;
        _resizePending = false;
        if (_boundModel is not { } vm) return;

        if (!vm.HasContent)
        {
            ClearDocument();
            return;
        }

        if (_renderCancellation is not null)
            _modelChangedWhileRendering = true;
        else
            Render(vm, keepPosition);
    }

    private void Render(OutputHtmlViewModel vm, bool keepPosition)
    {
        _renderCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _renderCancellation = cancellation;
        _modelChangedWhileRendering = false;
        var page = new ResultsPage(vm.Content, vm.Css, _toggledBoxes.ToHashSet(), ShowGeneratedLabels,
            ActualThemeVariant, _editorTheme);
        Rendering = RenderAsync(page, DocumentViewport(), keepPosition, cancellation);
    }

    private async Task RenderAsync(ResultsPage page, Size viewport, bool keepPosition, CancellationTokenSource cancellation)
    {
        IDocument? document = null;
        try
        {
            var previous = _document;
            // Output that only grew: just the new part is parsed, then appended to the page shown.
            if (previous is not null && AddedPartOf(page) is { } added)
            {
                var addedDocument = await Task.Run(() => ParseDocumentAsync(PageOf(added, withMenus: false), selectable: false,
                    cancellation.Token), cancellation.Token);
                try
                {
                    cancellation.Token.ThrowIfCancellationRequested();
                    if (ReferenceEquals(previous, _document) &&
                        await AppendAndShowAsync(previous, addedDocument, 0, page, TakeEndMark(addedDocument), viewport, keepPosition,
                            cancellation.Token))
                    {
                        ApplyCount++;
                        return;
                    }
                }
                finally
                {
                    addedDocument.Context.Dispose();
                }
            }

            var result = await Task.Run(async () =>
            {
                var parsed = await ParseDocumentAsync(PageOf(page, !ResultsBoxes.AnyIn(page.Content)), selectable: true,
                    cancellation.Token).ConfigureAwait(false);
                var endsClosed = TakeEndMark(parsed);
                return (Document: parsed, EndsClosed: endsClosed, KeptNodes: previous is null ? -1 : CountKeptNodes(previous, parsed));
            }, cancellation.Token);
            document = result.Document;
            cancellation.Token.ThrowIfCancellationRequested();

            // Output that only grew is appended to the page shown, which lays out the new part only.
            var grew = result.KeptNodes >= 0 && ReferenceEquals(previous, _document) &&
                       previous!.Body?.ChildNodes.Length == result.KeptNodes;
            if (grew && await AppendAndShowAsync(previous!, result.Document, result.KeptNodes, page, result.EndsClosed, viewport,
                    keepPosition, cancellation.Token))
            {
                ApplyCount++;
                return;
            }

            var width = await Task.Run(() => MeasureDocumentWidth(result.Document, viewport), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            // A resize or an initial layout can change the viewport while this document is being built.
            for (var current = DocumentViewport(); current.Width != viewport.Width; current = DocumentViewport())
            {
                viewport = current;
                width = await Task.Run(() => MeasureDocumentWidth(result.Document, viewport), cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
            }

            // The whole page is laid out here rather than on the UI thread when it is shown: with a long output that took
            // seconds, and a script writing all the time left the UI no time to respond.
            // The document's own device, as measured: a page that fits the viewport is not laid out a second time.
            var device = (DefaultRenderDevice)result.Document.Context.GetService<IRenderDevice>()!;
            device.ViewPortWidth = Math.Max(1, (int)Math.Round(Math.Max(width, viewport.Width)));
            device.ViewPortHeight = (int)viewport.Height;
            var prepared = await Task.Run(() => HtmlControl.PrepareDocument(result.Document, device), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();

            var hasSelection = previous?.GetSelection().IsCollapsed == false;
            var offset = keepPosition || hasSelection ? OutputScroll.Offset : (Vector?)null;
            SetDocumentWidth(viewport.Width, width);
            if (hasSelection) PreserveSelection(previous!, document);
            ReplaceDocument(document, prepared);
            document = null;

            _shownPage = (page, result.EndsClosed);
            _scrollToRestore = offset;
            _scrollToEndPending = offset is null;
            ApplyCount++;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Trace.TraceWarning("Could not render Results HTML ({0}).", ex.GetType().Name);
        }
        finally
        {
            document?.Context.Dispose();
            if (ReferenceEquals(_renderCancellation, cancellation))
            {
                _renderCancellation = null;
                if (_modelChangedWhileRendering) ScheduleApply();
            }
            cancellation.Dispose();
        }
    }

    // The part a page adds to the page shown, if that part alone transforms and parses into the nodes the whole page would add.
    private ResultsPage? AddedPartOf(ResultsPage page)
    {
        if (_shownPage is not ({ } shown, true) || shown.Css != page.Css || shown.ShowGeneratedLabels != page.ShowGeneratedLabels ||
            shown.Theme != page.Theme || !ReferenceEquals(shown.EditorTheme, page.EditorTheme) || !shown.ToggledBoxes.SetEquals(page.ToggledBoxes) ||
            page.Content.Length <= shown.Content.Length || !page.Content.StartsWith(shown.Content, StringComparison.Ordinal))
            return null;

        var added = page.Content[shown.Content.Length..];
        // Output without boxes numbers its table menus across the whole page.
        var boxes = ResultsBoxes.AnyIn(shown.Content);
        if (boxes != ResultsBoxes.AnyIn(page.Content) || !boxes && added.Contains("<table", StringComparison.OrdinalIgnoreCase))
            return null;
        return page with { Content = added, Css = "" };
    }

    // Whether the parser closed every element of the body before its end, so that markup appended later starts at the top level.
    // Formatting the parser would reconstruct after a closed element (the b in <div><b>x</div>) is not carried over: the added
    // part, parsed on its own, starts without it. Dump() output is well-formed, so only broken raw HTML shows it.
    private static bool TakeEndMark(IDocument document)
    {
        // The mark is the last node parsed: inside the innermost element left open, if any.
        for (var node = document.Body?.LastChild; node is not null; node = node.LastChild)
        {
            if (node is not IComment { Data: EndMark }) continue;
            var closed = ReferenceEquals(node.Parent, document.Body);
            node.RemoveFromParent();
            return closed;
        }

        return false;
    }

    private static async Task<IDocument> ParseDocumentAsync(string html, bool selectable, CancellationToken cancellationToken)
    {
        // Results can be restored from disk. Load only markup and inline assets from the document itself.
        var context = BrowsingContext.New(Configuration.Default.WithCss().WithRenderDevice(new DefaultRenderDevice()));
        try
        {
            var document = await context.OpenAsync(response => response.Content(html), cancellationToken).ConfigureAwait(false);
            foreach (var value in document.QuerySelectorAll(".dp-string"))
            {
                if (value.FirstChild is not IText text || !ReferenceEquals(text, value.LastChild)
                    || text.Data is not { Length: >= 2 } data || data[0] is not ('"' or '\'') || data[^1] != data[0])
                    continue;

                // The quotes are presentation. Copying a dumped string should give back the string value.
                var quote = document.CreateElement("span");
                quote.ClassName = "dp-string-quote";
                quote.TextContent = data[..1];
                text.Data = data[1..^1];
                value.InsertBefore(quote, text);
                value.AppendChild(quote.Clone(true));
            }
            cancellationToken.ThrowIfCancellationRequested();
            // Laid out with the geometry of its text from the start: the layout stays the page's until it changes.
            if (selectable) document.Context.GetDomHarness().IsTextSelectionEnabled = true;
            return document;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    private static void PreserveSelection(IDocument previous, IDocument next)
    {
        if (previous.Body is not { } body || next.Body is not { } nextBody ||
            next.Head is not { } head || previous.Head?.Equals(head) != true)
            return;

        var count = body.ChildNodes.Length;
        if (nextBody.ChildNodes.Length < count) return;
        for (var i = 0; i < count; i++)
            if (!body.ChildNodes[i]!.Equals(nextBody.ChildNodes[i])) return;

        var selection = previous.GetSelection();
        var nextSelection = next.GetSelection();
        if (ReferenceEquals(selection.AnchorNode, body) && selection.AnchorOffset == 0 &&
            ReferenceEquals(selection.FocusNode, body) && selection.FocusOffset == count)
        {
            nextSelection.SelectAllChildren(nextBody);
        }
        else if (CorrespondingNode(selection.AnchorNode, body, nextBody) is { } anchor &&
                 CorrespondingNode(selection.FocusNode, body, nextBody) is { } focus)
        {
            nextSelection.SetBaseAndExtent(anchor, selection.AnchorOffset, focus, selection.FocusOffset);
        }
    }

    private static INode? CorrespondingNode(INode? node, INode root, INode nextRoot)
    {
        var path = new Stack<int>();
        while (!ReferenceEquals(node, root))
        {
            if (node?.Parent is not { } parent) return null;
            var index = 0;
            foreach (var child in parent.ChildNodes)
            {
                if (ReferenceEquals(child, node)) break;
                index++;
            }

            path.Push(index);
            node = parent;
        }

        INode? next = nextRoot;
        while (path.TryPop(out var index))
            next = next?.ChildNodes[index];

        return next;
    }

    // The nodes of the page shown that the next page starts with, if it only adds nodes after them; else -1.
    private static int CountKeptNodes(IDocument previous, IDocument next)
    {
        if (previous.Body is not { } body || next.Body is not { } nextBody ||
            next.Head is not { } head || previous.Head?.Equals(head) != true)
            return -1;

        var count = body.ChildNodes.Length;
        var newNodes = nextBody.ChildNodes;
        if (newNodes.Length <= count) return -1;
        for (var i = 0; i < count; i++)
        {
            if (!body.ChildNodes[i]!.Equals(newNodes[i])) return -1;
        }

        return count;
    }

    // Appends the body nodes of next, from the given one on, to the page shown and shows them, a slice at a time: each slice is
    // laid out on the UI thread, and input is handled between them. False if they cannot be laid out on their own (or within
    // the width of the page); then the nodes of the slice that failed are removed again, and the whole page is to be laid out.
    private async Task<bool> AppendAndShowAsync(IDocument previous, IDocument next, int from, ResultsPage page, bool endsClosed,
        Size viewport, bool keepPosition, CancellationToken cancellationToken)
    {
        if (viewport.Width != _viewportWidth) return false;

        // Until the last slice is shown the document holds part of the page only.
        _shownPage = null;
        var nodes = next.Body!.ChildNodes.Skip(from).ToArray();
        for (var start = 0; start < nodes.Length; start += AppendedNodesPerSlice)
        {
            if (start > 0)
            {
                await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
                cancellationToken.ThrowIfCancellationRequested();
                if (!ReferenceEquals(previous, _document)) return true;
            }

            var appended = AppendNodes(previous, nodes.Skip(start).Take(AppendedNodesPerSlice));
            if (!TryShowAppended(previous, keepPosition))
            {
                foreach (var node in appended) node.RemoveFromParent();
                return false;
            }
        }

        _shownPage = (page, endsClosed);
        return true;
    }

    private static List<INode> AppendNodes(IDocument previous, IEnumerable<INode> nodes)
    {
        var body = previous.Body!;
        var count = body.ChildNodes.Length;
        var selection = previous.GetSelection();
        var allSelected = ReferenceEquals(selection.AnchorNode, body) && selection.AnchorOffset == 0 &&
                          ReferenceEquals(selection.FocusNode, body) && selection.FocusOffset == count;
        // Keep the selected DOM nodes alive during streaming output.
        var appended = nodes.Select(node => body.AppendChild(previous.Import(node, true))).ToList();
        if (allSelected) selection.SelectAllChildren(body);
        return appended;
    }

    // Shows the page with the nodes appended to it, if they could be laid out on their own.
    private bool TryShowAppended(IDocument document, bool keepPosition)
    {
        var device = (DefaultRenderDevice)document.Context.GetService<IRenderDevice>()!;
        if (HtmlControl.TryPrepareUpdatedDocument(document, device) is not { } prepared)
            return false;

        var hasSelection = document.GetSelection().IsCollapsed == false;
        _scrollToRestore = keepPosition || hasSelection ? OutputScroll.Offset : null;
        _scrollToEndPending = _scrollToRestore is null;
        OutputHtml.Document = prepared;
        return true;
    }

    private void ClearDocument()
    {
        _modelChangedWhileRendering = false;
        _renderCancellation?.Cancel();
        OutputHtml.Document = null;
        var document = _document;
        _document = null;
        if (document is not null)
        {
            if (Rendering.IsCompleted) document.Context.Dispose();
            else _ = DisposeAfterRenderingAsync(document, Rendering);
        }
        _shownPage = null;
        _scrollToRestore = null;
        _scrollToEndPending = false;
    }

    private static async Task DisposeAfterRenderingAsync(IDocument document, Task rendering)
    {
        try
        {
            await rendering;
        }
        finally
        {
            document.Context.Dispose();
        }
    }

    private void ReplaceDocument(IDocument document, HtmlDocument prepared)
    {
        // Keep the old DOM alive until the replacement has been measured and shown.
        var previous = _document;
        var previousRendererDocument = OutputHtml.Document;
        try
        {
            OutputHtml.Document = prepared;
        }
        catch
        {
            OutputHtml.Document = previousRendererDocument;
            throw;
        }

        _document = document;
        previous?.Context.Dispose();
    }

    private Size DocumentViewport()
    {
        var viewport = OutputScroll.Viewport;
        return new Size(Math.Floor(viewport.Width > 0 ? viewport.Width : Bounds.Width),
            Math.Max(1, (int)viewport.Height));
    }

    private void SetDocumentWidth(double viewportWidth, double measuredWidth)
    {
        _viewportWidth = viewportWidth;
        if (viewportWidth > 0) OutputHtml.Width = measuredWidth;
    }

    private static double MeasureDocumentWidth(IDocument document, Size viewport)
    {
        if (viewport.Width <= 0) return 0;

        var device = (DefaultRenderDevice)document.Context.GetService<IRenderDevice>()!;
        device.ViewPortWidth = Math.Max(1, (int)Math.Round(viewport.Width));
        device.ViewPortHeight = (int)viewport.Height;
        return Math.Max(viewport.Width, document.DocumentElement?.GetScrollWidth() ?? 0);
    }

    // Older output, kept from a version before the boxes, has tables without them.
    private static string PageOf(ResultsPage page, bool withMenus)
    {
        var body = ResultsBoxes.Show(page.Content, page.ToggledBoxes, page.ShowGeneratedLabels);
        if (withMenus) body = ResultsTables.WithMenus(body);
        body = CodeOutputHighlighter.Highlight(body, page.Theme, page.EditorTheme);
        return $$"""
                <html>
                <head>
                <style>{{page.Css}}</style>
                <style>.dp-string-quote, .dp-menubtn, a[href^="invoklet-"] { user-select: none; }</style>
                </head>
                <body>{{body}}<!--{{EndMark}}--></body></html>
                """;
    }

    // Folding a box or turning the labels shows the same results: the reader stays where they are.
    private void ShowAgainInPlace()
    {
        if (_boundModel is { } vm) Render(vm, keepPosition: true);
    }

    /// <summary>Whether a label made from a script's source text shows; one the script gave always does.</summary>
    internal bool ShowGeneratedLabels
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            ShowAgainInPlace();
        }
    }

    /// <summary>"Save results as HTML..." was chosen in the context menu.</summary>
    public event Action? SaveHtmlRequested;

    /// <summary>The "…" above a table was clicked and "Export to CSV" chosen; the number of the table (see <see cref="ResultsTables"/>).</summary>
    public event Action<int>? ExportTableRequested;

    /// <summary>The "…" of a box was clicked and "Export to CSV" chosen; the name of the box (see <see cref="ResultsBoxes"/>).</summary>
    public event Action<string>? ExportBoxRequested;

    private void OnLinkClicked(object? sender, HtmlRendererRoutedEventArgs<HtmlLinkClickedEventArgs> e)
    {
        if (e.Event is { } link && Activate(link.Link, atPointer: true)) link.Handled = true;
    }

    // Pointer and keyboard activation use the same Results actions.
    private bool Activate(string link, bool atPointer)
    {
        if (link.StartsWith(CodeOutputHighlighter.CopyPrefix, StringComparison.Ordinal))
        {
            try
            {
                var fragment = link.IndexOf('#');
                var encoded = link[CodeOutputHighlighter.CopyPrefix.Length..(fragment < 0 ? link.Length : fragment)];
                if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                    _ = CopyToClipboardAsync(clipboard, Encoding.UTF8.GetString(Convert.FromBase64String(WebUtility.UrlDecode(encoded))));
            }
            catch (FormatException) { }
        }
        else if (ResultsBoxes.ToggleOf(link) is { } toggle)
        {
            if (!_toggledBoxes.Remove(toggle)) _toggledBoxes.Add(toggle);
            ShowAgainInPlace();
        }
        else if (ResultsBoxes.TableLinkOf(link) is { } box)
        {
            ShowExportMenu(() => ExportBoxRequested?.Invoke(box), atPointer);
        }
        else if (ResultsTables.TableOf(link) is { } table)
        {
            ShowExportMenu(() => ExportTableRequested?.Invoke(table), atPointer);
        }
        else if (link.StartsWith('#') && _document?.GetElementById(Uri.UnescapeDataString(link[1..])) is { } anchor)
        {
            OutputScroll.Offset = new Vector(OutputScroll.Offset.X, BoundsOf(anchor).Top);
        }
        else if (Uri.TryCreate(link, UriKind.Absolute, out var uri)
                 && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                 && TopLevel.GetTopLevel(this) is { } topLevel)
        {
            _ = topLevel.Launcher.LaunchUriAsync(uri);
        }
        else
        {
            return false;
        }
        return true;
    }

    internal bool FocusResults(NavigationMethod method = NavigationMethod.Unspecified) => OutputHtml.Focus(method);

    internal Task CopyResultsAsync()
    {
        var text = OutputHtml.SelectedText;
        if (text.Length == 0 || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return Task.CompletedTask;

        // The renderer can add spaces between the visual parts of a single wrapped token.
        if (text.Contains(' ') && _document?.GetSelection() is { IsCollapsed: false } selection
            && selection.GetRangeAt(0).ToString() is { Length: > 0 } source
            && !source.Any(char.IsWhiteSpace) && text.Replace(" ", "", StringComparison.Ordinal) == source)
            text = source;

        return CopyToClipboardAsync(clipboard, text.ReplaceLineEndings(Environment.NewLine));
    }

    internal void SelectAllResults() => OutputHtml.SelectAll();

    private async void CopyResults(object? sender, RoutedEventArgs e) => await CopyResultsAsync();
    private void SelectAllResults(object? sender, RoutedEventArgs e) => SelectAllResults();
    private void SaveResults(object? sender, RoutedEventArgs e) => SaveHtmlRequested?.Invoke();

    private static async Task CopyToClipboardAsync(IClipboard clipboard, string text)
    {
        try
        {
            await clipboard.SetTextAsync(text);
        }
        catch (InvalidOperationException)
        {
            // Clipboard ownership can disappear while the output window is closing.
        }
    }

    private void ShowExportMenu(Action export, bool atPointer)
    {
        var item = new MenuItem { Header = "Export to CSV..." };
        item.Click += (_, _) => export();
        new MenuFlyout { Items = { item } }.ShowAt(atPointer ? OutputHtml : KeyboardFocusRing, showAtPointer: atPointer);
    }

    private void OnKeyDownInPanel(object? sender, KeyEventArgs e)
    {
        if (Application.Current?.PlatformSettings?.HotkeyConfiguration.Copy.Any(key => key.Matches(e)) == true)
        {
            e.Handled = true;
            _ = CopyResultsAsync();
            return;
        }

        switch (e.Key)
        {
            case Key.Tab when e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift:
                var next = ResultsBoxes.NextLink(Links().Select(l => l.GetAttribute("href")!), _keyboardLink, e.KeyModifiers == KeyModifiers.None);
                MoveKeyboardFocus(next);
                // Past the last one the key leaves the panel, as it would any control.
                e.Handled = next is not null;
                break;
            case Key.Enter or Key.Space when _keyboardLink is { } link && e.KeyModifiers == KeyModifiers.None:
                e.Handled = Activate(link, atPointer: false);
                break;
            default:
                // The panel scrolls on these keys, after this.
                if (_keyboardLink is not null) Dispatcher.UIThread.Post(() => PlaceFocusRing(false));
                break;
        }
    }

    private void MoveKeyboardFocus(string? link)
    {
        _keyboardLink = link;
        if (link is null) KeyboardFocusRing.IsVisible = false;
        AutomationProperties.SetName(OutputHtml, link is null ? "Results"
            : link.StartsWith(CodeOutputHighlighter.CopyPrefix, StringComparison.Ordinal) ? "Copy code"
            : ResultsBoxes.ToggleOf(link) is not null ? "Results: fold or open this table" : "Results: table actions");
        PlaceFocusRing(true);
    }

    // The ring on the link the keyboard is on, wherever the page lies now. A link the page no longer has takes the ring away.
    private void PlaceFocusRing(bool bringIntoView)
    {
        if (_keyboardLink is null) return;
        var target = Links().FirstOrDefault(l => l.GetAttribute("href") == _keyboardLink);
        if (target is null || !OutputHtml.IsKeyboardFocusWithin)
        {
            if (target is null) _keyboardLink = null;
            KeyboardFocusRing.IsVisible = false;
            return;
        }

        var rect = BoundsOf(target);
        var offset = OutputScroll.Offset;
        var viewport = OutputScroll.Viewport;
        if (bringIntoView)
        {
            var x = rect.Left < offset.X || rect.Right > offset.X + viewport.Width ? Math.Max(0, rect.Left - 8) : offset.X;
            var y = rect.Top < offset.Y || rect.Bottom > offset.Y + viewport.Height ? Math.Max(0, rect.Top - 8) : offset.Y;
            OutputScroll.Offset = offset = new Vector(x, y);
        }
        KeyboardFocusRing.Margin = new Thickness(rect.Left - offset.X - 2, rect.Top - offset.Y - 2, 0, 0);
        KeyboardFocusRing.Width = rect.Width + 4;
        KeyboardFocusRing.Height = rect.Height + 4;
        KeyboardFocusRing.IsVisible = true;
    }

    private Point? PageTextBoundary(Point point)
    {
        if (_document?.Body is not { } body) return null;
        var bounds = BoundsOf(body);
        if (point.Y < bounds.Top) return bounds.TopLeft;
        if (point.Y >= bounds.Bottom) return bounds.BottomRight;
        return null;
    }

    private void BeginSelectionAtPageEdge(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(OutputHtml).Properties.IsLeftButtonPressed) return;

        MoveKeyboardFocus(null);
        if (PageTextBoundary(e.GetPosition(OutputHtml)) is not { } point) return;
        // Replacing the renderer's implicit capture ends any selection it started.
        OutputHtml.Focus();
        e.Pointer.Capture(OutputHtml);
        var harness = _document!.Context.GetDomHarness();
        harness.BeginTextSelection(point.X, point.Y, e.ClickCount, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        e.Handled = true;
        OutputHtml.RefreshSelection();
    }

    private void ExtendSelectionAtPageEdge(object? sender, PointerEventArgs e)
    {
        if (_document?.Context.GetDomHarness() is not { IsSelectingText: true } harness) return;
        var point = e.GetPosition(OutputHtml);
        var edge = PageTextBoundary(point);
        if (edge is null && !ReferenceEquals(e.Pointer.Captured, OutputHtml)) return;

        point = edge ?? point;
        harness.ExtendTextSelection(point.X, point.Y);
        e.Handled = true;
        OutputHtml.RefreshSelection();
    }

    private void EndSelectionAtPageEdge(object? sender, PointerReleasedEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer.Captured, OutputHtml)) return;

        _document?.Context.GetDomHarness().EndTextSelection();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private IEnumerable<IElement> Links() => _document?.QuerySelectorAll("a[href]") ?? Enumerable.Empty<IElement>();

    private static Rect BoundsOf(IElement element)
    {
        var rect = element.GetBoundingClientRect();
        return new Rect(rect.X, rect.Y, rect.Width, rect.Height);
    }

    private sealed record ResultsPage(string Content, string Css, HashSet<string> ToggledBoxes, bool ShowGeneratedLabels,
        ThemeVariant Theme, IRawTheme? EditorTheme);

    private string? _keyboardLink;
    private readonly HashSet<string> _toggledBoxes = [];

    internal bool KeyboardRingShownForTests => KeyboardFocusRing.IsVisible;
    internal string? KeyboardLinkForTests => _keyboardLink;
    internal string? RenderedHtml => _document?.DocumentElement?.OuterHtml;
    internal Task Rendering { get; private set; } = Task.CompletedTask;
    internal int ApplyCount { get; private set; }
    internal Vector ScrollOffsetForTests => OutputScroll.Offset;
    internal IDocument? RenderedDocument => _document;
}
