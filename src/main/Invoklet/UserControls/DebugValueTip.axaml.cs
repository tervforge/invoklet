using Avalonia.Controls;
using Avalonia.Input;
using Invoklet.UserControls.Models;

namespace Invoklet.UserControls;

public partial class DebugValueTip : UserControl
{
    public DebugValueTip() : this(new DebugLocal("", "", "")) { }

    public DebugValueTip(DebugLocal root)
    {
        InitializeComponent();
        DataContext = root;
        Tree.ItemsSource = new[] { root };
        // The tree borrows the sidebar's row template, whose chevron is drawn only: a press on a row opens it.
        Tree.AddHandler(PointerPressedEvent, (_, e) => NavigationTreeRows.ToggleOnPress(e), handledEventsToo: true);
    }

    internal TreeView TreeForTests => Tree;
}
