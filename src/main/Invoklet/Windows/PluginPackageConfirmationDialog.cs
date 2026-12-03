using Avalonia;
using Avalonia.Controls;
using Invoklet.Plugins;
using Invoklet.TemplatedControls;

namespace Invoklet.Windows;

internal sealed class PluginPackageConfirmationDialog : InvokletDialogWindow
{
    public PluginPackageConfirmationDialog(string title, string message, string action, DialogKind kind = DialogKind.Question)
    {
        Title = title;
        Bind(BackgroundProperty, this.GetResourceObservable("Invoklet.Panel.BackgroundBrush"));
        var cancel = new Button { Content = "Cancel", IsCancel = true, IsDefault = kind == DialogKind.Warning };
        var confirm = new Button { Content = action, IsDefault = kind != DialogKind.Warning };
        cancel.Click += (_, _) => Close(false);
        confirm.Click += (_, _) => Close(true);
        Content = new DialogLayout
        {
            Heading = title,
            Message = message,
            Kind = kind,
            Actions = new StackPanel
            {
                Orientation = global::Avalonia.Layout.Orientation.Horizontal,
                Spacing = 8,
                Children = { cancel, confirm },
            },
        };
    }

    public static PluginPackageConfirmationDialog ForInstall(PluginManifest manifest, string path, string? requiredFor = null,
        string? updatingFrom = null)
    {
        var roles = string.Join(", ", manifest.Roles.Keys.Select(PluginRoles.Name).Order(StringComparer.Ordinal));
        var publisher = manifest.Publisher ?? "Not specified";
        var source = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        var version = updatingFrom is null ? manifest.Version : $"{updatingFrom} → {manifest.Version}";
        var message = $"{manifest.DisplayName}\nID: {manifest.Id}\nVersion: {version}\nRole: {roles}\nPublisher: {publisher}\nSource: {source}\n\n";
        if (requiredFor is not null)
            message += $"Required by {requiredFor}.\n\n";
        if (manifest.RequiresCode)
            message += "This plugin runs with the same permissions as Invoklet. Approve it only if you trust its source.\n\n";
        message += "Approval applies to these package contents. ";
        message += updatingFrom is null ? "The plugin will be available after restarting Invoklet."
            : "The new version will take effect after restarting Invoklet.";
        var title = updatingFrom is null ? "Install plugin?" : "Update plugin?";
        var action = updatingFrom is not null ? "Approve and update" : requiredFor is null ? "Approve and install" : "Approve dependency";
        return new PluginPackageConfirmationDialog(title, message, action, manifest.RequiresCode ? DialogKind.Warning : DialogKind.Question);
    }
}
