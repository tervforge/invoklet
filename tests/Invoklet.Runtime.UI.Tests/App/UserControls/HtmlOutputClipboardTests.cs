using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Invoklet.UserControls;
using Invoklet.UserControls.Models;
using TervForge.HtmlRenderer.Avalonia;
using Xunit;

namespace Invoklet.Runtime.UI.Tests.App.UserControls;

public class HtmlOutputClipboardTests
{
    private static RawInputModifiers Modifiers(KeyModifiers modifiers)
        => (modifiers.HasFlag(KeyModifiers.Control) ? RawInputModifiers.Control : 0)
            | (modifiers.HasFlag(KeyModifiers.Meta) ? RawInputModifiers.Meta : 0)
            | (modifiers.HasFlag(KeyModifiers.Alt) ? RawInputModifiers.Alt : 0)
            | (modifiers.HasFlag(KeyModifiers.Shift) ? RawInputModifiers.Shift : 0);

    private static async Task<(Window Window, OutputHtmlView View, HtmlLabel Html)> ShowResultsAsync(string text)
    {
        var model = new OutputHtmlViewModel();
        model.Append($"<div>{text}</div>");
        var view = new OutputHtmlView { DataContext = model };
        var window = new Window { Width = 600, Height = 300, Content = view };
        window.Show();
        await OutputHtmlViewTests.FlushPendingApply(view);
        window.UpdateLayout();
        return (window, view, view.FindControl<HtmlLabel>("OutputHtml")!);
    }

    [AvaloniaFact]
    public async Task FocusedResults_Should_CopySelection_WithPlatformShortcut()
    {
        var (window, view, output) = await ShowResultsAsync("Selected result text");
        try
        {
            view.FocusResults();
            var hotkeys = Application.Current!.PlatformSettings!.HotkeyConfiguration;
            var select = hotkeys.SelectAll.First();
            var copy = hotkeys.Copy.First();
            window.KeyPressQwerty(PhysicalKey.A, Modifiers(select.KeyModifiers));
            Assert.Contains("Selected result text", output.SelectedText);
            var transfer = new DataTransfer();
            transfer.Add(DataTransferItem.CreateText("sentinel"));
            await window.Clipboard!.SetDataAsync(transfer);
            window.KeyPressQwerty(PhysicalKey.C, Modifiers(copy.KeyModifiers));
            Assert.Contains("Selected result text", await window.Clipboard!.TryGetTextAsync());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task CopyShortcut_Should_NotBubblePastResults_WhilePlainLettersRemainUnhandled()
    {
        var (window, view, _) = await ShowResultsAsync("Result");
        try
        {
            var bubbled = 0;
            window.KeyDown += (_, _) => bubbled++;
            view.FocusResults();
            var copy = Application.Current!.PlatformSettings!.HotkeyConfiguration.Copy.First();
            window.KeyPressQwerty(PhysicalKey.C, Modifiers(copy.KeyModifiers));
            Assert.Equal(0, bubbled);
            window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.None);
            Assert.Equal(1, bubbled);
        }
        finally { window.Close(); }
    }

    // On macOS the menu bar takes Cmd+A and Cmd+C before the results see them: its Edit commands call these.
    [AvaloniaFact]
    public async Task SelectAllAndCopy_Should_DoWhatTheirKeysDo_ForTheEditMenu()
    {
        var (window, view, output) = await ShowResultsAsync("Menu copied text");
        try
        {
            view.SelectAllResults();
            Assert.Contains("Menu copied text", output.SelectedText);
            await view.CopyResultsAsync();
            Assert.Contains("Menu copied text", await window.Clipboard!.TryGetTextAsync());
        }
        finally { window.Close(); }
    }

    // A right click (Control-click on macOS) opens the context menu to copy the selection: it must not clear it, even off the text.
    [AvaloniaFact]
    public async Task RightClick_Should_KeepTheSelection_EvenOffTheText()
    {
        var (window, view, output) = await ShowResultsAsync("Kept text");
        try
        {
            output.SelectAll();

            window.MouseDown(new Point(500, 250), MouseButton.Right);
            window.MouseUp(new Point(500, 250), MouseButton.Right);

            Assert.Contains("Kept text", output.SelectedText);
            Assert.True(view.FindControl<ScrollViewer>("OutputScroll")!.ContextMenu!.IsOpen);
        }
        finally { window.Close(); }
    }
}
