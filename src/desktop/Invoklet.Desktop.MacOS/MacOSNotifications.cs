using System.Runtime.InteropServices;

namespace Invoklet.Desktop.MacOS;

/// <summary>
/// Notification Center banners through NSUserNotificationCenter: deprecated by Apple but still delivered, and unlike
/// UNUserNotificationCenter it needs no authorization callback. Its delegate presents a banner even while Invoklet is
/// the active app, as it stays after its only window is minimized. Outside an app bundle there is no center and
/// nothing is shown.
/// </summary>
internal static class MacOSNotifications
{
    // NSInformationalRequest: the Dock icon bounces once.
    private const nint InformationalRequest = 10;

    private delegate byte ShouldPresent(IntPtr self, IntPtr selector, IntPtr center, IntPtr notification);

    // Kept alive for as long as the delegate class can call it.
    private static readonly ShouldPresent AlwaysPresent = (_, _, _, _) => 1;
    private static IntPtr _delegate;

    /// <summary>On the UI thread; does nothing on other systems.</summary>
    public static void Show(string title, string message)
    {
        if (!OperatingSystem.IsMacOS()) return;
        var pool = objc_autoreleasePoolPush();
        try
        {
            var center = Send(Class("NSUserNotificationCenter"), Selector("defaultUserNotificationCenter"));
            if (center != IntPtr.Zero)
            {
                if (_delegate == IntPtr.Zero) _delegate = CreateDelegate();
                Send(center, Selector("setDelegate:"), _delegate);
                var notification = Send(Send(Class("NSUserNotification"), Selector("alloc")), Selector("init"));
                Send(notification, Selector("setTitle:"), Text(title));
                Send(notification, Selector("setInformativeText:"), Text(message));
                Send(notification, Selector("setSoundName:"), Text("DefaultSoundName"));
                Send(center, Selector("deliverNotification:"), notification);
                Send(notification, Selector("release"));
            }
            // Only while Invoklet is not the active app; the banner covers the other case.
            Send(Send(Class("NSApplication"), Selector("sharedApplication")), Selector("requestUserAttention:"), InformationalRequest);
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    private static IntPtr CreateDelegate()
    {
        var type = objc_allocateClassPair(Class("NSObject"), "InvokletNotificationDelegate", 0);
        // c@:@@ — BOOL (id self, SEL _cmd, NSUserNotificationCenter*, NSUserNotification*)
        class_addMethod(type, Selector("userNotificationCenter:shouldPresentNotification:"),
            Marshal.GetFunctionPointerForDelegate(AlwaysPresent), "c@:@@");
        objc_registerClassPair(type);
        return Send(Send(type, Selector("alloc")), Selector("init"));
    }

    private static IntPtr Text(string value) => Send(Class("NSString"), Selector("stringWithUTF8String:"), value);

    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    [DllImport(ObjC, EntryPoint = "objc_getClass")]
    private static extern IntPtr Class([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "sel_registerName")]
    private static extern IntPtr Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC)]
    private static extern IntPtr objc_allocateClassPair(IntPtr superclass, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, nuint extraBytes);

    [DllImport(ObjC)]
    private static extern void objc_registerClassPair(IntPtr type);

    [DllImport(ObjC)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool class_addMethod(IntPtr type, IntPtr selector, IntPtr implementation, [MarshalAs(UnmanagedType.LPUTF8Str)] string types);

    [DllImport(ObjC)]
    private static extern IntPtr objc_autoreleasePoolPush();

    [DllImport(ObjC)]
    private static extern void objc_autoreleasePoolPop(IntPtr pool);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr argument);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string argument);
}
