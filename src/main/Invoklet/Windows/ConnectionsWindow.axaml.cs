using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Invoklet.Services;
using Invoklet.Windows.Models;

namespace Invoklet.Windows;

// Closes with true after the list was saved, false/null otherwise.
public partial class ConnectionsWindow : Window
{
    public ConnectionsWindow(ConnectionsWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        // A row with children handles its own double tap (it expands or collapses), so the tree's handler asks for handled ones too.
        ResourceTree.AddHandler(DoubleTappedEvent, ResourceTree_DoubleTapped, RoutingStrategies.Bubble, handledEventsToo: true);
        Closing += OnClosing;
        Closed += (_, _) => viewModel.Dispose();
        // One Add entry per driver this Invoklet has, in registration order.
        var menu = (MenuFlyout)AddButton.Flyout!;
        foreach (var driver in viewModel.Drivers)
            menu.Items.Add(new MenuItem { Header = driver.DisplayName, Command = viewModel.AddCommand, CommandParameter = driver });
    }

    public ConnectionsWindow() => InitializeComponent();

    // The path comes back whole: the form keeps what the user types, and a placeholder or a relative path is typed by hand.
    private async void ChooseFolderButton_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Select the script's folder", AllowMultiple = false });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) viewModel.BaseFolder = path;
    }

    private async void BrowseButton_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ConnectionFieldViewModel field) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Select " + field.Param.Label, AllowMultiple = false });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) field.Text = path;
    }

    private async void CreateDatabaseButton_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ConnectionFieldViewModel { CanCreateFile: true, FileCreator: { } creator } field } button)
            return;

        button.IsEnabled = false;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Create SQLite database",
                SuggestedFileName = "database.db",
                DefaultExtension = "db",
                ShowOverwritePrompt = false,
            });
            if (file is null) return;
            if (file.TryGetLocalPath() is not { } path)
            {
                await new ErrorDialog("Could not create database", "Choose a local file path.").ShowDialog(this);
                return;
            }

            var result = await Task.Run(() => creator.CreateFileAsync(path, CancellationToken.None));
            if (!IsVisible) return;
            if (result.Succeeded)
                field.Text = path;
            else
                await new ErrorDialog("Could not create database", result.Message).ShowDialog(this);
        }
        catch (Exception ex)
        {
            if (IsVisible)
                await new ErrorDialog("Could not create database", ex.Message).ShowDialog(this);
        }
        finally { button.IsEnabled = true; }
    }

    // Opens with a new connection of that driver selected, ready to be filled in.
    internal void StartNew(string driverId)
    {
        if (ViewModel is not { } vm || vm.Drivers.FirstOrDefault(d => d.Id == driverId) is not { } driver) return;
        if (!vm.HasLoadError) vm.AddCommand.Execute(driver).Subscribe(_ => { }, _ => { });
    }

    // Opens at that connection, if it is in the list.
    internal void Select(string connectionName)
    {
        if (ViewModel?.Connections.FirstOrDefault(c => c.Name == connectionName) is { } connection) ViewModel.SelectedConnection = connection;
    }

    private ConnectionsWindowViewModel? ViewModel => DataContext as ConnectionsWindowViewModel;

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.Save() == true)
            Close(true);
    }

    private bool _askingToSave;

    private async void Cancel_Click(object? sender, RoutedEventArgs e) => await CloseAskingToSaveAsync();

    // The window's own close button asks too. A programmatic Close (Save/Cancel, the app shutting
    // down, tests) never does.
    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.IsProgrammatic || ViewModel is not { HasChanges: true }) return;
        e.Cancel = true;
        await CloseAskingToSaveAsync();
    }

    internal async Task CloseAskingToSaveAsync()
    {
        if (_askingToSave) return;
        if (ViewModel is not { HasChanges: true } vm)
        {
            Close(false);
            return;
        }

        _askingToSave = true;
        try
        {
            var choice = await UnsavedChangesDialog
                .WithMessage("The connections have unsaved changes. Save them?")
                .ShowDialog<UnsavedChangesResult?>(this);
            switch (choice)
            {
                // A failed save (an invalid entry, a store that changed) keeps the window open.
                case UnsavedChangesResult.Save when vm.Save():
                    Close(true);
                    break;
                case UnsavedChangesResult.DontSave:
                    Close(false);
                    break;
            }
        }
        finally
        {
            _askingToSave = false;
        }
    }

    /// <summary>Shows a generated source at a line in Assembly Explorer; set by whoever opens the window.</summary>
    internal Func<string, int, string, Task>? OpenSource { get; set; }

    // The row under the pointer, not the selected one: a double tap on empty space opens nothing.
    private async void ResourceTree_DoubleTapped(object? sender, TappedEventArgs e)
    {
        var visual = e.Source as Visual;
        while (visual is not null and not TreeViewItem) visual = visual.GetVisualParent();
        if (OpenSource is { } open && (visual as TreeViewItem)?.DataContext is ConnectionResourceViewModel { Source: { } source } resource)
            await open(source.Text, source.Line, resource.Name);
    }

    private void ResourceTree_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ViewModel is not { } viewModel || sender is not TreeView tree) return;
        viewModel.SelectedResource = tree.SelectedItem as ConnectionResourceViewModel;
    }
}
