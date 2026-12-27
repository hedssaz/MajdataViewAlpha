using System.Runtime.InteropServices;
using MajdataCore;

namespace MajdataMac;

// The layer behind Avalonia's drawing that shows the surfaces of View.
internal sealed class PreviewLayer
{
    private readonly IntPtr host, stage, picture;
    private readonly Lock gate = new();
    private IntPtr view;
    private Size area;
    private PreviewLink.Frame shown;

    internal PreviewLayer()
    {
        using var pool = new Cocoa.Pool();
        host = Cocoa.Send(Cocoa.Class("NSView"), "new");
        stage = Cocoa.Send(Cocoa.Class("CALayer"), "new");
        picture = Cocoa.Send(Cocoa.Class("CALayer"), "new");
        Cocoa.Send(host, "setWantsLayer:", true);
        Cocoa.Send(stage, "setBackgroundColor:", Cocoa.Send(Cocoa.Send(Cocoa.Class("NSColor"), "blackColor"), "CGColor"));
        Cocoa.Send(stage, "setMasksToBounds:", true);
        Cocoa.Send(picture, "setOpaque:", true);
        Cocoa.Send(stage, "addSublayer:", picture);
        Cocoa.Send(Cocoa.Send(host, "layer"), "addSublayer:", stage);
    }

    // Attach, Detach and Place belong to the UI thread. The layer of Avalonia's view is the one it draws
    // in, so this needs a view behind that one.
    internal void Attach(IntPtr avalonia)
    {
        const long below = -1;
        view = avalonia;
        PlaceView(Cocoa.Send(view, "superview"), Cocoa.Selector("addSubview:positioned:relativeTo:"), host, below, view);
    }

    internal void Detach()
    {
        Cocoa.Send(host, "removeFromSuperview");
        view = IntPtr.Zero;
    }

    // From the top left corner of the window's content.
    internal void Place(Rect value)
    {
        if (view == IntPtr.Zero) return;
        lock (gate)
        {
            area = value.Size;
            Change(() =>
            {
                // Avalonia's view does not resize its neighbours.
                var window = Cocoa.SendRect(view, "frame");
                Cocoa.SetFrame(host, window.X, window.Y, window.Width, window.Height);
                Cocoa.SetFrame(stage, value.X, window.Height - value.Bottom, value.Width, value.Height);
                Fit();
            });
        }
    }

    // On any thread, as Clear.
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
            if (frame.Width == 0 || area.Width <= 0) return default;
            var scale = Math.Min(area.Width / frame.Width, area.Height / frame.Height);
            var size = new Size(frame.Width * scale, frame.Height * scale);
            return new Rect(new Point(Math.Floor((area.Width - size.Width) / 2), Math.Floor((area.Height - size.Height) / 2)), size);
        }
    }

    private void Fit()
    {
        var place = Picture;
        Cocoa.SetFrame(picture, place.X, area.Height - place.Bottom, place.Width, place.Height);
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
