using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;

namespace Invoklet.Desktop.Windows;

/// <summary>
/// Invoklet on Windows: windows draw their own title bars inside the system's border. With a dark
/// theme the system's part of a window — its border, and the title bar of a window that keeps the
/// system's — is made dark as well, instead of staying light.
/// </summary>
public sealed class WindowsDesktopIntegration : IDesktopIntegration
{
    // DWMWA_USE_IMMERSIVE_DARK_MODE: Windows 10 20H1 and later; older versions ignore it.
    private const int UseImmersiveDarkMode = 20;

    public IReadOnlyList<SystemSetting> Settings { get; } = [];

    public WindowFrame MainWindowFrame => WindowFrame.CustomTitleBar;

    public AppBuilder ConfigurePlatform(AppBuilder builder, ISystemSettingsReader settings)
        => builder.UsePlatformDetect();

    public void OnApplicationStarted(Application application)
    {
        if (!OperatingSystem.IsWindows()) return;
        var open = new List<Window>();
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            window.Opened += (_, _) =>
            {
                open.Add(window);
                ApplyTheme(window, application.ActualThemeVariant);
            };
            window.Closed += (_, _) => open.Remove(window);
        });
        application.ActualThemeVariantChanged += (_, _) =>
        {
            foreach (var window in open) ApplyTheme(window, application.ActualThemeVariant);
        };
    }

    private static void ApplyTheme(Window window, ThemeVariant theme)
    {
        if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle() is not { } handle) return;
        var dark = theme == ThemeVariant.Dark ? 1 : 0;
        // Best effort: a failure leaves the system's light title bar.
        _ = DwmSetWindowAttribute(handle.Handle, UseImmersiveDarkMode, ref dark, sizeof(int));
    }

    // A toast banner, and a taskbar flash that stops once the window comes to the front.
    public void Notify(Window window, string title, string message)
    {
        if (!OperatingSystem.IsWindows()) return;
        WindowsToasts.Show(title, message);
        if (window.TryGetPlatformHandle() is not { } handle) return;
        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Window = handle.Handle,
            Flags = FlashTray | FlashUntilForeground,
        };
        _ = FlashWindowEx(ref info);
    }

    private const uint FlashTray = 0x2;
    private const uint FlashUntilForeground = 0xC;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
