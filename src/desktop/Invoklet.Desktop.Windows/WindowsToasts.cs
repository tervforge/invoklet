using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace Invoklet.Desktop.Windows;

/// <summary>
/// Toast banners through the WinRT ToastNotificationManager, called over its ABI so that Invoklet needs no Windows
/// SDK projection or package. An unpackaged app is named to Windows by an AppUserModelID registered under
/// HKCU\Software\Classes\AppUserModelId with its display name and icon, so neither a Start menu shortcut nor an
/// installer step is needed. Fails quietly where toasts are unavailable (Windows before 10, or turned off).
/// </summary>
internal static unsafe class WindowsToasts
{
    private const string AppId = "Invoklet";

    private static readonly Guid XmlDocumentIO = new("6cd0e74e-ee65-4489-9ebf-ca43e87ba637");
    private static readonly Guid XmlDocument = new("f7f3a506-1e87-42d6-bcfb-b8c809fa5494");
    private static readonly Guid ToastNotificationFactory = new("04124b20-82c6-4229-b109-fd9ed4662b53");
    private static readonly Guid ToastNotificationManagerStatics = new("50ac103f-d235-4598-bbef-98fe4d1a3ad4");

    private static bool _registered;

    /// <summary>On the UI thread, which Avalonia has already initialized for COM; does nothing on other systems.</summary>
    public static void Show(string title, string message)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            Register();
            ShowToast($"""
                <toast><visual><binding template="ToastGeneric">
                <text>{SecurityElement.Escape(title)}</text><text>{SecurityElement.Escape(message)}</text>
                </binding></visual></toast>
                """);
        }
        catch (Exception)
        {
            // Best effort: a failing HRESULT, a registry refusal or a missing combase API leaves the taskbar flash alone.
        }
    }

    // Written on every start rather than once, so the icon follows Invoklet when its folder moves.
    private static void Register()
    {
        if (_registered || !OperatingSystem.IsWindows()) return;
        using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppId}");
        key.SetValue("DisplayName", "Invoklet");
        var icon = Path.Combine(AppContext.BaseDirectory, "invoklet.png");
        if (File.Exists(icon)) key.SetValue("IconUri", icon);
        _registered = true;
    }

    private static void ShowToast(string xml)
    {
        IntPtr document = 0, documentIO = 0, xmlDocument = 0, factory = 0, toast = 0, statics = 0, notifier = 0;
        try
        {
            using (var name = new HString("Windows.Data.Xml.Dom.XmlDocument"))
                Check(RoActivateInstance(name.Handle, out document));
            documentIO = QueryInterface(document, XmlDocumentIO);
            using (var content = new HString(xml))
                Check(Call(documentIO, 6, content.Handle)); // IXmlDocumentIO.LoadXml
            xmlDocument = QueryInterface(document, XmlDocument);

            factory = ActivationFactory("Windows.UI.Notifications.ToastNotification", ToastNotificationFactory);
            Check(Call(factory, 6, xmlDocument, out toast)); // IToastNotificationFactory.CreateToastNotification

            statics = ActivationFactory("Windows.UI.Notifications.ToastNotificationManager", ToastNotificationManagerStatics);
            using (var id = new HString(AppId))
                Check(Call(statics, 7, id.Handle, out notifier)); // IToastNotificationManagerStatics.CreateToastNotifierWithId
            Check(Call(notifier, 6, toast)); // IToastNotifier.Show
        }
        finally
        {
            foreach (var pointer in (ReadOnlySpan<IntPtr>)[notifier, statics, toast, factory, xmlDocument, documentIO, document])
                if (pointer != 0) Marshal.Release(pointer);
        }
    }

    private static IntPtr ActivationFactory(string className, Guid iid)
    {
        using var name = new HString(className);
        Check(RoGetActivationFactory(name.Handle, iid, out var factory));
        return factory;
    }

    private static IntPtr QueryInterface(IntPtr pointer, Guid iid)
    {
        Check(Marshal.QueryInterface(pointer, in iid, out var result));
        return result;
    }

    // The method in vtable slot `slot`; slots 0-5 are IUnknown's and IInspectable's.
    private static int Call(IntPtr self, int slot, IntPtr argument)
        => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)(*(void***)self)[slot])(self, argument);

    private static int Call(IntPtr self, int slot, IntPtr argument, out IntPtr result)
    {
        IntPtr value;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)(*(void***)self)[slot])(self, argument, &value);
        result = hr >= 0 ? value : 0;
        return hr;
    }

    private static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);

    private readonly struct HString : IDisposable
    {
        public HString(string value) => Check(WindowsCreateString(value, (uint)value.Length, out Handle));

        public readonly IntPtr Handle;

        public void Dispose() => WindowsDeleteString(Handle);
    }

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, uint length, out IntPtr hstring);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll")]
    private static extern int RoActivateInstance(IntPtr classId, out IntPtr instance);

    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(IntPtr classId, in Guid iid, out IntPtr factory);
}
