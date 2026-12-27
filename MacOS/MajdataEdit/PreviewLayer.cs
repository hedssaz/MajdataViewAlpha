using System.Runtime.InteropServices;
using MajdataCore;

namespace MajdataMac;

// The layer behind Avalonia's drawing that shows the surfaces of View.
internal sealed class PreviewLayer
{
    private readonly IntPtr host, picture;
    private readonly Lock gate = new();
    private Rect place;
    private PreviewLink.Frame shown;

    internal PreviewLayer()
    {
        using var pool = new Cocoa.Pool();
        host = Cocoa.Send(Cocoa.Class("NSView"), "new");
        var backdrop = Cocoa.Send(Cocoa.Class("CALayer"), "new");
        picture = Cocoa.Send(Cocoa.Class("CALayer"), "new");
        Cocoa.Send(host, "setWantsLayer:", true);
        // Wider than any window. While the hole moves, nothing else must show through.
        const double all = 16384;
        Cocoa.SetFrame(backdrop, 0, 0, all, all);
        Cocoa.Send(backdrop, "setBackgroundColor:", Cocoa.Send(Cocoa.Send(Cocoa.Class("NSColor"), "blackColor"), "CGColor"));
        Cocoa.Send(picture, "setOpaque:", true);
        Cocoa.Send(Cocoa.Send(host, "layer"), "addSublayer:", backdrop);
        Cocoa.Send(Cocoa.Send(host, "layer"), "addSublayer:", picture);
    }

    // Attach and Detach belong to the UI thread, and the rest may be called on any. The layer of Avalonia's view is
    // the one it draws in, so this needs a view behind that one. It has no size, and does not clip its layers.
    internal void Attach(IntPtr avalonia)
    {
        const long below = -1;
        PlaceView(Cocoa.Send(avalonia, "superview"), Cocoa.Selector("addSubview:positioned:relativeTo:"), host, below, avalonia);
    }

    internal void Detach() => Cocoa.Send(host, "removeFromSuperview");

    // In points from the bottom left corner of the window's content.
    internal void Place(Rect value)
    {
        lock (gate)
        {
            if (place == value) return;
            place = value;
            Change(Fit);
        }
    }

    internal void Show(IntPtr surface, PreviewLink.Frame frame)
    {
        lock (gate)
        {
            var resized = (frame.Width, frame.Height) != (shown.Width, shown.Height);
            shown = frame;
            Change(() =>
            {
                Cocoa.Send(picture, "setContents:", surface);
                // The picture fills the top left corner of its surface, and this rectangle counts from the bottom.
                double width = IOSurfaceGetWidth(surface), height = IOSurfaceGetHeight(surface);
                SetRect(picture, Cocoa.Selector("setContentsRect:"), 0, 1 - frame.Height / height, frame.Width / width, frame.Height / height);
                if (resized) Fit();
            });
        }
    }

    internal void Clear()
    {
        lock (gate)
        {
            shown = default;
            Change(() => Cocoa.Send(picture, "setContents:", IntPtr.Zero));
        }
    }

    // Where the picture is in the control. While View follows a change of size, its last picture keeps its proportions.
    internal Rect Picture
    {
        get
        {
            var frame = shown;
            if (frame.Width == 0 || place.Width <= 0) return default;
            var scale = Math.Min(place.Width / frame.Width, place.Height / frame.Height);
            var size = new Size(frame.Width * scale, frame.Height * scale);
            return new Rect(new Point(Math.Floor((place.Width - size.Width) / 2), Math.Floor((place.Height - size.Height) / 2)), size);
        }
    }

    private void Fit()
    {
        var inner = Picture;
        Cocoa.SetFrame(picture, place.X + inner.X, place.Bottom - inner.Bottom, inner.Width, inner.Height);
    }

    private static void Change(Action action)
    {
        using var pool = new Cocoa.Pool();
        var transaction = Cocoa.Class("CATransaction");
        Cocoa.Send(transaction, "begin");
        Cocoa.Send(transaction, "setDisableActions:", true);
        action();
        Cocoa.Send(transaction, "commit");
        // Without a run loop on this thread nothing else would send the change off.
        Cocoa.Send(transaction, "flush");
    }

    private const string Runtime = "/usr/lib/libobjc.dylib", Surfaces = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void PlaceView(IntPtr target, IntPtr selector, IntPtr view, long place, IntPtr other);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SetRect(IntPtr target, IntPtr selector, double x, double y, double width, double height);
    [DllImport(Surfaces)] private static extern nuint IOSurfaceGetWidth(IntPtr surface);
    [DllImport(Surfaces)] private static extern nuint IOSurfaceGetHeight(IntPtr surface);
}
