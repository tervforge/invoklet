using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;

namespace Invoklet.Avalonia.CodeTextEditor;

/// <summary>
/// The box a rename opens right over the name in the editor, instead of a dialog: the name is selected for typing, Enter
/// takes the new one (only when it can be an identifier), Escape or a click elsewhere keeps the old one.
/// </summary>
internal sealed class InlineNameBox
{
    private readonly CodeTextEditor _editor;
    private readonly Popup _popup;
    private readonly TaskCompletionSource<string?> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public InlineNameBox(CodeTextEditor editor, string currentName)
    {
        _editor = editor;
        Box = new TextBox
        {
            Text = currentName,
            FontFamily = editor.FontFamily,
            FontSize = editor.FontSize,
            MinWidth = Math.Max(80, editor.FontSize * (currentName.Length + 4) * 0.6),
            MinHeight = 0,
            Padding = new Thickness(2, 0),
        };
        Box.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        _popup = new Popup
        {
            PlacementTarget = editor.TextArea.TextView,
            InheritsTransform = true,
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = PopupAnchor.TopLeft,
            PlacementGravity = PopupGravity.BottomRight,
            IsLightDismissEnabled = true,
            Child = Box,
        };
        _popup.Closed += (_, _) => Finish(null);
    }

    internal TextBox Box { get; }

    /// <summary>Shows the box with its left edge at <paramref name="offset"/>; completes with the new name, or null.</summary>
    public Task<string?> AskAsync(int offset)
    {
        var textView = _editor.TextArea.TextView;
        var location = _editor.Document.GetLocation(offset);
        var position = textView.GetVisualPosition(new TextViewPosition(location), VisualYPosition.LineTop) - textView.ScrollOffset;
        _popup.HorizontalOffset = position.X - Box.Padding.Left - 1;
        _popup.VerticalOffset = position.Y - 1;
        ((ISetLogicalParent)_popup).SetParent(TopLevel.GetTopLevel(_editor.TextArea));
        _popup.IsOpen = true;
        Box.Focus();
        Box.SelectAll();
        return _result.Task;
    }

    /// <summary>What Enter would take: true for a name that can be an identifier.</summary>
    internal bool IsValid(string? name)
        => !string.IsNullOrEmpty(name) && (char.IsLetter(name[0]) || name[0] == '_')
           && name.Skip(1).All(c => char.IsLetterOrDigit(c) || c == '_' || _editor.IdentifierChars.Contains(c));

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (IsValid(Box.Text)) Finish(Box.Text);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Finish(null);
        }
    }

    private void Finish(string? name)
    {
        if (!_result.TrySetResult(name)) return;
        _popup.IsOpen = false;
        ((ISetLogicalParent)_popup).SetParent(null);
        _editor.TextArea.Focus();
    }
}
