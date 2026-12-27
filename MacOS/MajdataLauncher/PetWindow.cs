using System.Runtime.InteropServices;
using System.Windows;

namespace MajdataMac;

// AppKit settings that let a window float above everything without ever taking the keyboard.
internal static class PetWindow
{
    [StructLayout(LayoutKind.Sequential)] internal readonly record struct NativePoint(double X, double Y);
    private const string Runtime = "/usr/lib/libobjc.dylib";
    [DllImport(Runtime)] private static extern IntPtr sel_registerName(string name);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern NativePoint Location(IntPtr target, IntPtr selector);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr Begin(IntPtr target, IntPtr selector, ulong options, IntPtr reason);

    internal static bool LeftButtonDown => (Cocoa.SendInteger(Cocoa.Class("NSEvent"), "pressedMouseButtons") & 1) != 0;
    internal static Point Mouse
    {
        get
        {
            var at = Pair(Cocoa.Class("NSEvent"), "mouseLocation");
            return new Point(at.X, SystemParameters.PrimaryScreenHeight - at.Y);
        }
    }

    internal static bool ReducesMotion =>
        (Cocoa.SendInteger(Cocoa.Send(Cocoa.Class("NSWorkspace"), "sharedWorkspace"), "accessibilityDisplayShouldReduceMotion") & 1) != 0;

    // An NSPoint or NSSize.
    internal static NativePoint Pair(IntPtr target, string selector) => Location(target, sel_registerName(selector));

    // The top edge of the Dock, or the lower edge of the screen that contains the point.
    internal static double VisibleBottom(Point at)
    {
        var height = SystemParameters.PrimaryScreenHeight;
        var screens = Cocoa.Send(Cocoa.Class("NSScreen"), "screens");
        for (nint index = 0; index < Cocoa.SendInteger(screens, "count"); index++)
        {
            var screen = Cocoa.SendIndex(screens, "objectAtIndex:", index);
            var frame = Cocoa.SendRect(screen, "frame");
            if (new Rect(frame.X, height - frame.Y - frame.Height, frame.Width, frame.Height).Contains(at))
                return height - Cocoa.SendRect(screen, "visibleFrame").Y;
        }
        return height;
    }

    internal static void NeverActivate(IntPtr window)
    {
        // The flag behind NSWindowStyleMaskNonactivatingPanel, which AppKit only offers to panels.
        Cocoa.Send(window, "_setPreventsActivation:", true);
        Cocoa.Send(window, "setCanBecomeKeyWindow:", false);
        Cocoa.Send(window, "setCanHide:", false);
    }

    // AppKit activates a program when its event loop starts. A program that may not be activated at
    // that moment leaves the keyboard where it is.
    internal static void StartInBackground()
    {
        const int accessory = 1, prohibited = 2;
        var app = Cocoa.Send(Cocoa.Class("NSApplication"), "sharedApplication");
        Cocoa.SendIndex(app, "setActivationPolicy:", prohibited);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => Cocoa.SendIndex(app, "setActivationPolicy:", accessory), Avalonia.Threading.DispatcherPriority.Background);
    }

    // Hiding a program makes the system activate the one used before it. The pet itself stays.
    internal static void GiveBackFocus()
    {
        var app = Cocoa.Send(Cocoa.Class("NSApplication"), "sharedApplication");
        if ((Cocoa.SendInteger(app, "isActive") & 1) == 0) return;
        Cocoa.Send(app, "hide:", IntPtr.Zero);
        Cocoa.Send(app, "unhideWithoutActivation");
    }

    internal static void Float(IntPtr window)
    {
        const int floating = 3, allSpaces = 1, stationary = 1 << 4, ignoresCycle = 1 << 6, besideFullScreen = 1 << 8;
        Cocoa.SendIndex(window, "setLevel:", floating);
        Cocoa.SendIndex(window, "setCollectionBehavior:", allSpaces | stationary | ignoresCycle | besideFullScreen);
    }

    // Edit expects an answer within seconds even when the pet has been out of sight for hours.
    internal static void PreventAppNap()
    {
        using var pool = new Cocoa.Pool();
        const ulong userInitiatedAllowingIdleSleep = 0x00EFFFFF;
        var activity = Begin(Cocoa.Send(Cocoa.Class("NSProcessInfo"), "processInfo"), sel_registerName("beginActivityWithOptions:reason:"),
            userInitiatedAllowingIdleSleep, Cocoa.Text("Desktop pet"));
        Cocoa.Send(activity, "retain");
    }
}
