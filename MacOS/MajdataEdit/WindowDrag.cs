using System.Runtime.InteropServices;
using System.Windows;
using Avalonia.Threading;

namespace MajdataEdit;

// AppKit only drags a window that received the press itself. A page torn out of the sidebar gets a
// new window while the button is held on the main one, so that window follows the pointer here.
internal static class WindowDrag
{
    internal static void FollowMouse(Window window)
    {
        if (!ButtonDown) return;
        var start = Mouse();
        var grip = new Point(start.X - window.Left, start.Y - window.Top);
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(8) };
        timer.Tick += (_, _) =>
        {
            if (!ButtonDown || window.Native is not { IsVisible: true }) { timer.Stop(); return; }
            var at = Mouse();
            window.Left = at.X - grip.X;
            window.Top = at.Y - grip.Y;
        };
        timer.Start();
    }

    private static bool ButtonDown => (MajdataMac.Cocoa.SendInteger(Event, "pressedMouseButtons") & 1) != 0;
    private static IntPtr Event => MajdataMac.Cocoa.Class("NSEvent");
    private static Point Mouse()
    {
        var position = Location(Event, Selector("mouseLocation"));
        return new Point(position.X, SystemParameters.PrimaryScreenHeight - position.Y);
    }

    [StructLayout(LayoutKind.Sequential)] private readonly struct NativePoint { public readonly double X, Y; }
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "sel_registerName")] private static extern IntPtr Selector(string name);
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")] private static extern NativePoint Location(IntPtr target, IntPtr selector);
}
