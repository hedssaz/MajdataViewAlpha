using System.Runtime.InteropServices;

namespace MajdataMac;

// Lets the mouse reach what lies under the empty parts of a window. AppKit does this by itself only
// for windows without layers. While the pointer is over an empty part the window ignores the mouse
// and hears about it from a global monitor, which needs no permission for mouse movement and costs
// nothing while the pointer rests.
internal sealed unsafe class ClickThrough : IDisposable
{
    [DllImport("/usr/lib/libobjc.dylib")] private static extern IntPtr sel_registerName(string name);
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr AddMonitor(IntPtr type, IntPtr selector, ulong mask, IntPtr handler);

    private static ClickThrough? listening;
    private static IntPtr handler;
    private readonly Avalonia.Controls.Window window;
    private readonly IntPtr native;
    private readonly Func<Point, bool> solid;
    private readonly Func<bool> held;
    private IntPtr monitor;

    internal ClickThrough(Avalonia.Controls.Window window, IntPtr native, Func<Point, bool> solid, Func<bool> held)
    {
        (this.window, this.native, this.solid, this.held) = (window, native, solid, held);
        window.AddHandler(InputElement.PointerEnteredEvent, Moved, RoutingStrategies.Direct, true);
        window.AddHandler(InputElement.PointerMovedEvent, Moved, RoutingStrategies.Tunnel, true);
        window.PositionChanged += (_, _) => Update();
    }

    internal bool Ignoring => monitor != IntPtr.Zero;

    private void Moved(object? sender, PointerEventArgs e) => Update();

    internal void Update()
    {
        var mouse = PetWindow.Mouse;
        var at = new Point(mouse.X - window.Position.X, mouse.Y - window.Position.Y);
        Ignore(window.IsVisible && !held() && new Rect(window.Bounds.Size).Contains(at) && !solid(at));
    }

    private void Ignore(bool ignore)
    {
        if (ignore == Ignoring) return;
        Cocoa.Send(native, "setIgnoresMouseEvents:", ignore);
        var events = Cocoa.Class("NSEvent");
        if (ignore)
        {
            const ulong mouseMoved = 1 << 5, leftDragged = 1 << 6, rightDragged = 1 << 7;
            if (handler == IntPtr.Zero) handler = Cocoa.GlobalBlock(&MovedElsewhere);
            listening = this;
            using var pool = new Cocoa.Pool();
            monitor = Cocoa.Send(AddMonitor(events, sel_registerName("addGlobalMonitorForEventsMatchingMask:handler:"),
                mouseMoved | leftDragged | rightDragged, handler), "retain");
        }
        else
        {
            Cocoa.Send(events, "removeMonitor:", monitor);
            Cocoa.Send(monitor, "release");
            (monitor, listening) = (IntPtr.Zero, null);
        }
    }

    // The monitor must not be removed while AppKit is calling it.
    [UnmanagedCallersOnly]
    private static void MovedElsewhere(IntPtr block, IntPtr e) => Avalonia.Threading.Dispatcher.UIThread.Post(() => listening?.Update());

    public void Dispose() { if (Ignoring) Ignore(false); }
}
