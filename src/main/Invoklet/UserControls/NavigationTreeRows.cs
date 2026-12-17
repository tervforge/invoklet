using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Invoklet.UserControls;

/// <summary>
/// Clicks on the rows of the sidebar's trees (TreeView.navigation in Resources/NavigationStyles.axaml),
/// as in VS Code's explorer: a left press anywhere on a row, its indent and chevron included, opens or
/// folds a row that has children. The row template leaves the chevron out of hit testing and keeps the
/// header presenter unnamed for TreeViewItem, so this is the only thing that toggles a row by pointer.
/// </summary>
internal static class NavigationTreeRows
{
    /// <summary>The row under an event's source, or null on the tree's empty space.</summary>
    public static TreeViewItem? RowAt(object? source)
    {
        var visual = source as Visual;
        while (visual is not null and not TreeViewItem)
            visual = visual.GetVisualParent();
        return visual as TreeViewItem;
    }

    /// <summary>A press of the primary button that is not macOS's Control-click (Services/ControlClick).</summary>
    public static bool IsPrimaryPress(PointerPressedEventArgs e)
        => e.GetCurrentPoint(null).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed
           && !(e.KeyModifiers.HasFlag(KeyModifiers.Control) && OperatingSystem.IsMacOS());

    /// <summary>Opens or folds the pressed row when the press is a primary press on a row with children.</summary>
    public static void ToggleOnPress(PointerPressedEventArgs e)
    {
        if (!IsPrimaryPress(e)) return;
        // A press in a row's rename box places the caret; it does not fold the row.
        for (var visual = e.Source as Visual; visual is not null and not TreeViewItem; visual = visual.GetVisualParent())
            if (visual is TextBox) return;
        if (RowAt(e.Source) is { ItemCount: > 0 } row)
            row.SetCurrentValue(TreeViewItem.IsExpandedProperty, !row.IsExpanded); // keeps a bound IsExpanded bound
    }
}
