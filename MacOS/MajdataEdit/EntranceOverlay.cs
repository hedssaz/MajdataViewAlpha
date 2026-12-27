using System.Runtime.InteropServices;
using MajdataCore;

namespace MajdataEdit;

// Pictures of windows that move over the desktop in transparent windows of their own, one per
// display because a window appears on one display only. Core Animation runs the motion in the window
// server, so a busy editor cannot disturb it. Rectangles are in points from the top left of the
// primary display, times on the clock of MacEntrance.Now. Use it on the UI thread.
internal sealed class EntranceOverlay : IDisposable
{
    private readonly List<(IntPtr Window, IntPtr Layer, Point Origin)> stages = [];
    private readonly double primaryHeight = System.Windows.SystemParameters.PrimaryScreenHeight;
    private readonly float frameRate;

    // Opens right above the given window and covers every display that the area touches.
    internal EntranceOverlay(nint above, Rect area)
    {
        using var pool = new Cocoa.Pool();
        var screens = Cocoa.Send(Cocoa.Class("NSScreen"), "screens");
        for (nint index = 0; index < Cocoa.SendInteger(screens, "count"); index++)
        {
            var screen = Cocoa.SendIndex(screens, "objectAtIndex:", index);
            var frame = Cocoa.SendRect(screen, "frame");
            if (!new Rect(frame.X, primaryHeight - frame.Y - frame.Height, frame.Width, frame.Height).Intersects(area)) continue;
            frameRate = Math.Max(frameRate, Cocoa.SendInteger(screen, "maximumFramesPerSecond"));
            stages.Add(OpenStage(frame, above));
        }
    }

    private static (IntPtr, IntPtr, Point) OpenStage(Cocoa.NativeRect frame, nint above)
    {
        const ulong borderless = 0, buffered = 2;
        const int noAnimation = 2, ignoresCycle = 1 << 6;
        var window = CreateWindow(Cocoa.Send(Cocoa.Class("NSWindow"), "alloc"), Cocoa.Selector("initWithContentRect:styleMask:backing:defer:"),
            frame, borderless, buffered, false);
        Cocoa.Send(window, "setReleasedWhenClosed:", false);
        Cocoa.Send(window, "setOpaque:", false);
        Cocoa.Send(window, "setBackgroundColor:", Cocoa.Send(Cocoa.Class("NSColor"), "clearColor"));
        Cocoa.Send(window, "setHasShadow:", false);
        Cocoa.Send(window, "setIgnoresMouseEvents:", true);
        Cocoa.Send(window, "setExcludedFromWindowsMenu:", true);
        Cocoa.SendIndex(window, "setAnimationBehavior:", noAnimation);
        Cocoa.SendIndex(window, "setCollectionBehavior:", ignoresCycle);
        var view = Cocoa.Send(window, "contentView");
        var layer = Cocoa.Send(Cocoa.Class("CALayer"), "layer");
        Cocoa.Send(view, "setLayer:", layer);
        Cocoa.Send(view, "setWantsLayer:", true);
        Order(window, Cocoa.Selector("orderWindow:relativeTo:"), 1, above);
        return (window, layer, new Point(frame.X, frame.Y));
    }

    internal Card Add(MacWindowPicture picture, bool behind)
    {
        using var pool = new Cocoa.Pool();
        return new Card(this, picture, behind);
    }

    public void Dispose()
    {
        using var pool = new Cocoa.Pool();
        foreach (var (window, _, _) in stages)
        {
            Cocoa.Send(window, "close");
            Cocoa.Send(window, "release");
        }
        stages.Clear();
    }

    // Changes everything inside in the same frame and without the animations layers have by default.
    internal static void Apply(Action change)
    {
        using var pool = new Cocoa.Pool();
        var transaction = Cocoa.Class("CATransaction");
        Cocoa.Send(transaction, "begin");
        Cocoa.Send(transaction, "setDisableActions:", true);
        try { change(); }
        finally { Cocoa.Send(transaction, "commit"); }
        MacEntrance.Commit();
    }

    // One window. The shadow is a layer of its own, because it must fade while the shadow of the real
    // window appears beneath it; the opaque part hides that window until the end.
    internal sealed class Card
    {
        private readonly record struct Parts(IntPtr Slide, IntPtr Grow, IntPtr Shadow, IntPtr Body, double X, double Y);
        private readonly List<Parts> copies = [];
        private readonly EntranceOverlay overlay;

        internal Card(EntranceOverlay overlay, MacWindowPicture picture, bool behind)
        {
            this.overlay = overlay;
            var (body, shadow) = Split(picture);
            var width = picture.Width + 2 * MacWindowPicture.Margin;
            var height = picture.Height + 2 * MacWindowPicture.Margin;
            foreach (var (_, stage, origin) in overlay.stages)
            {
                var x = picture.X + picture.Width / 2 - origin.X;
                var y = overlay.primaryHeight - picture.Y - picture.Height / 2 - origin.Y;
                var slide = NewLayer();
                SetPoint(slide, Cocoa.Selector("setPosition:"), x, y);
                var grow = NewLayer();
                SetBounds(grow, Cocoa.Selector("setBounds:"), 0, 0, width, height);
                Cocoa.Send(slide, "addSublayer:", grow);
                copies.Add(new Parts(slide, grow, Picture(grow, shadow, width, height), Picture(grow, body, width, height), x, y));
                if (behind) Cocoa.Send(stage, "insertSublayer:atIndex:", slide, IntPtr.Zero);
                else Cocoa.Send(stage, "addSublayer:", slide);
            }
            CFRelease(body);
            CFRelease(shadow);
        }

        private static IntPtr NewLayer() => Cocoa.Send(Cocoa.Class("CALayer"), "layer");

        private static IntPtr Picture(IntPtr parent, IntPtr image, double width, double height)
        {
            var layer = NewLayer();
            Cocoa.SetFrame(layer, 0, 0, width, height);
            Cocoa.Send(layer, "setContents:", image);
            // Smooth while the window is small, and exact at its full size.
            Cocoa.Send(layer, "setMinificationFilter:", Cocoa.Text("trilinear"));
            Cocoa.Send(parent, "addSublayer:", layer);
            return layer;
        }

        // The place of the window, as a distance from its final place.
        internal void Offset(double x)
        {
            foreach (var copy in copies) SetValue(copy.Slide, "position.x", copy.X + x);
        }

        internal void GrowFrom(Vector distance, double scale, EntranceMotion.Curve curve, double begin, double duration)
        {
            foreach (var copy in copies)
            {
                Animate(copy.Grow, "position.x", begin, duration, [distance.X, 0], [0, 1], [curve]);
                Animate(copy.Grow, "position.y", begin, duration, [-distance.Y, 0], [0, 1], [curve]);
                Animate(copy.Grow, "transform.scale", begin, duration, [scale, 1], [0, 1], [curve]);
            }
        }

        // Squeezes the window to a distance from its final place and lets it spring there.
        internal void Slide(double from, double squeezed, EntranceMotion.Curve squeeze, EntranceMotion.Curve spring, double begin)
        {
            foreach (var copy in copies)
                Animate(copy.Slide, "position.x", begin, EntranceMotion.ReleasePhase, [copy.X + from, copy.X + squeezed, copy.X],
                    [0, EntranceMotion.SqueezePart, 1], [squeeze, spring]);
        }

        internal void FadeIn(double begin, double duration)
        {
            foreach (var copy in copies) Animate(copy.Slide, "opacity", begin, duration, [0, 1], [0, 1], [linear]);
        }

        internal void FadeShadow(double begin, double duration)
        {
            foreach (var copy in copies) Animate(copy.Shadow, "opacity", begin, duration, [1, 0], [0, 1], [EntranceMotion.ShadowFade]);
        }

        internal void Opacity(double value)
        {
            foreach (var copy in copies) SetValue(copy.Slide, "opacity", value);
        }

        internal void ShadowOpacity(double value)
        {
            foreach (var copy in copies) SetValue(copy.Shadow, "opacity", value);
        }

        internal void Remove()
        {
            foreach (var copy in copies) Cocoa.Send(copy.Slide, "removeFromSuperlayer");
            copies.Clear();
        }

        private static readonly EntranceMotion.Curve linear = new(1 / 3d, 2 / 3d);

        // The layer keeps the last value afterwards and shows the first one until the start.
        private void Animate(IntPtr layer, string property, double begin, double duration, double[] values, double[] times, EntranceMotion.Curve[] curves)
        {
            SetValue(layer, property, values[^1]);
            var animation = Cocoa.Send(Cocoa.Class("CAKeyframeAnimation"), "animationWithKeyPath:", Cocoa.Text(property));
            Cocoa.Send(animation, "setValues:", Cocoa.Array(values.Select(Number)));
            Cocoa.Send(animation, "setKeyTimes:", Cocoa.Array(times.Select(Number)));
            Cocoa.Send(animation, "setTimingFunctions:", Cocoa.Array(curves.Select(curve => CreateCurve(Cocoa.Class("CAMediaTimingFunction"),
                Cocoa.Selector("functionWithControlPoints::::"), 1 / 3f, (float)curve.First, 2 / 3f, (float)curve.Second))));
            SetDouble(animation, Cocoa.Selector("setBeginTime:"), begin);
            SetDouble(animation, Cocoa.Selector("setDuration:"), duration);
            Cocoa.Send(animation, "setFillMode:", Cocoa.Text("backwards"));
            var rate = overlay.frameRate;
            if (rate > 60) SetRange(animation, Cocoa.Selector("setPreferredFrameRateRange:"), rate, rate, rate);
            Cocoa.Send(layer, "addAnimation:forKey:", animation, Cocoa.Text(property));
        }

        private static IntPtr Number(double value) => CreateNumber(Cocoa.Class("NSNumber"), Cocoa.Selector("numberWithDouble:"), value);
        private static void SetValue(IntPtr layer, string property, double value) =>
            Cocoa.Send(layer, "setValue:forKeyPath:", Number(value), Cocoa.Text(property));

        // Together both images are exactly the picture, so nothing changes where they meet.
        private static (IntPtr Body, IntPtr Shadow) Split(MacWindowPicture picture)
        {
            const uint opaque = 0xFF000000;
            var body = new byte[picture.Pixels.Length];
            var shadow = new byte[picture.Pixels.Length];
            var source = MemoryMarshal.Cast<byte, uint>(picture.Pixels);
            var opaquePixels = MemoryMarshal.Cast<byte, uint>(body.AsSpan());
            var otherPixels = MemoryMarshal.Cast<byte, uint>(shadow.AsSpan());
            for (var index = 0; index < source.Length; index++)
                if (source[index] >= opaque) opaquePixels[index] = source[index];
                else otherPixels[index] = source[index];
            var space = IntPtr.Zero;
            if (picture.ColorProfile.Length > 0)
            {
                var profile = CFDataCreate(IntPtr.Zero, picture.ColorProfile, picture.ColorProfile.Length);
                space = CGColorSpaceCreateWithICCData(profile);
                CFRelease(profile);
            }
            if (space == IntPtr.Zero) space = CGColorSpaceCreateDeviceRGB();
            var images = (CreateImage(picture, body, space), CreateImage(picture, shadow, space));
            CFRelease(space);
            return images;
        }

        private static IntPtr CreateImage(MacWindowPicture picture, byte[] pixels, IntPtr space)
        {
            const uint premultipliedFirstLittleEndian = 0x2002;
            var data = CFDataCreate(IntPtr.Zero, pixels, pixels.Length);
            var provider = CGDataProviderCreateWithCFData(data);
            var image = CGImageCreate(picture.PixelWidth, picture.PixelHeight, 8, 32, picture.Stride, space, premultipliedFirstLittleEndian, provider, IntPtr.Zero, 1, 0);
            CFRelease(provider);
            CFRelease(data);
            return image;
        }
    }

    private const string Runtime = "/usr/lib/libobjc.dylib", Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern IntPtr CreateWindow(IntPtr target, IntPtr selector, Cocoa.NativeRect content, ulong style, ulong backing, [MarshalAs(UnmanagedType.I1)] bool defer);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void Order(IntPtr target, IntPtr selector, nint place, nint other);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SetPoint(IntPtr target, IntPtr selector, double x, double y);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SetBounds(IntPtr target, IntPtr selector, double x, double y, double width, double height);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SetDouble(IntPtr target, IntPtr selector, double value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SetRange(IntPtr target, IntPtr selector, float minimum, float maximum, float preferred);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr CreateNumber(IntPtr target, IntPtr selector, double value);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern IntPtr CreateCurve(IntPtr target, IntPtr selector, float x1, float y1, float x2, float y2);
    [DllImport(Foundation)] private static extern IntPtr CFDataCreate(IntPtr allocator, byte[] bytes, nint length);
    [DllImport(Foundation)] private static extern void CFRelease(IntPtr value);
    [DllImport(Graphics)] private static extern IntPtr CGDataProviderCreateWithCFData(IntPtr data);
    [DllImport(Graphics)] private static extern IntPtr CGColorSpaceCreateDeviceRGB();
    [DllImport(Graphics)] private static extern IntPtr CGColorSpaceCreateWithICCData(IntPtr data);
    [DllImport(Graphics)] private static extern IntPtr CGImageCreate(nint width, nint height, nint componentBits, nint pixelBits, nint rowBytes,
        IntPtr space, uint format, IntPtr provider, IntPtr decode, byte interpolate, int intent);
}
