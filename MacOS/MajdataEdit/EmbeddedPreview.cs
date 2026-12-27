using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Metal;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using MajdataCore;
using SkiaSharp;

namespace MajdataMac;

// Shows the picture of a View that has no window of its own (see PreviewLink.cs) and sends it the pointer.
public sealed class EmbeddedPreview : FrameworkElement
{
    private const int Smallest = 100;

    // For now a development switch; the menu entry will replace it.
    internal static bool Enabled { get; } = Environment.GetEnvironmentVariable("MAJDATA_ONE_WINDOW") == "1";

    private readonly PreviewLink link;
    private readonly PreviewPictures pictures;
    private readonly Avalonia.Threading.DispatcherTimer watch;
    private CompositionCustomVisual? visual;

    // Has to run before View starts, because View looks for the marker first of all.
    internal EmbeddedPreview(AlphaSession session)
    {
        File.WriteAllText(Path.Combine(session.DirectoryPath, PreviewLink.Marker), "1");
        link = new PreviewLink(session);
        pictures = new PreviewPictures(link, sender => sender == AlphaSession.Read(session.Id).ViewPid,
            () => Avalonia.Threading.Dispatcher.UIThread.Post(InvalidateVisual));
        ClipToBounds = true;
        watch = new() { Interval = TimeSpan.FromMilliseconds(250) };
        watch.Tick += (_, _) => { if (this.FindLogicalAncestorOfType<Window>() is { } window) FramePacer.Check(window, () => false); };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        visual = ElementComposition.GetElementVisual(this)!.Compositor.CreateCustomVisual(new Painter(pictures));
        ElementComposition.SetElementChildVisual(this, visual);
        visual.SendHandlerMessage(true);
        ResizeView();
        watch.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        visual?.SendHandlerMessage(false);
        ElementComposition.SetElementChildVisual(this, null);
        visual = null;
        watch.Stop();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        ResizeView();
    }

    private void ResizeView()
    {
        if (visual == null) return;
        visual.Size = new Vector(Bounds.Width, Bounds.Height);
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        // Square, because View cuts off the ring in any other shape, and whole points, so that View's window can have this size.
        var side = (int)(Math.Floor(Math.Min(Bounds.Width, Bounds.Height)) * scale);
        if (side >= Smallest) link.Wanted = (side, side);
    }

    // Lies under the picture and shows while there is none.
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        if (pictures.Live) return;
        var text = new FormattedText("预览启动中…", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default), 13, Brushes.Gray);
        context.DrawText(text, new Point((Bounds.Width - text.Width) / 2, (Bounds.Height - text.Height) / 2));
    }

    #region Pointer

    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); Send(PreviewLink.Pointer.Move, 0, e); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Button(e.GetCurrentPoint(this).Properties.PointerUpdateKind) is not { } button) return;
        e.Pointer.Capture(this);
        Send(PreviewLink.Pointer.Down, button, e);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Button(e.GetCurrentPoint(this).Properties.PointerUpdateKind) is not { } button) return;
        Send(PreviewLink.Pointer.Up, button, e);
        e.Handled = true;
    }

    private static int? Button(PointerUpdateKind kind) => kind switch
    {
        PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => 0,
        PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => 1,
        _ => null
    };

    private void Send(PreviewLink.Pointer kind, int button, PointerEventArgs e)
    {
        var place = e.GetPosition(this);
        var picture = pictures.Place(Bounds.Size);
        if (!pictures.Live || picture.Width <= 0) return;
        link.Send(new() { Kind = kind, Button = button,
            X = (float)((place.X - picture.X) / picture.Width), Y = (float)((place.Y - picture.Y) / picture.Height) });
    }

    #endregion

    // Draws on the render thread, so that a busy UI thread does not hold up the preview.
    private sealed class Painter(PreviewPictures pictures) : CompositionCustomVisualHandler
    {
        private bool running;

        public override void OnMessage(object message)
        {
            running = (bool)message;
            if (running) RegisterForNextAnimationFrameUpdate();
        }

        public override void OnAnimationFrameUpdate()
        {
            if (!running) return;
            RegisterForNextAnimationFrameUpdate();
            if (pictures.Tick()) Invalidate();
        }

        public override void OnRender(ImmediateDrawingContext context)
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()!.Lease();
            pictures.Draw(lease, new Size(EffectiveSize.X, EffectiveSize.Y));
        }
    }
}

// The pictures that View has handed over. Tick and Draw belong to the render thread.
internal sealed class PreviewPictures
{
    // The layer has three drawables. Once the fourth frame is being drawn, the GPU is through with the first.
    private const int FramesInFlight = 3;

    private sealed class Picture : IDisposable
    {
        public long Surface;
        public IntPtr Memory, Texture;
        public SKImage? Image;
        public GRBackendTexture? Backend;

        public void Dispose()
        {
            Image?.Dispose();
            Backend?.Dispose();
            if (Texture != IntPtr.Zero) Cocoa.Send(Texture, "release");
            CFRelease(Memory);
        }
    }

    private readonly PreviewLink link;
    private readonly Action changed;
    private readonly ConcurrentQueue<PreviewLink.Received> arrived = new();
    private readonly Picture?[] slots = new Picture?[PreviewLink.Slots];
    private readonly Queue<IntPtr> held = new();
    private long drawn;
    private PreviewLink.Frame shown;
    private uint view;
    private volatile bool live;

    internal bool Live => live;
    internal PreviewLink.Frame Shown => shown;

    internal PreviewPictures(PreviewLink link, Func<int, bool> isView, Action changed)
    {
        this.link = link;
        this.changed = changed;
        var port = link.Listen();
        new Thread(() =>
        {
            while (true)
            {
                if (!PreviewLink.TryReceive(port, -1, out var message) || message.Port == 0) continue;
                if (isView(message.Sender)) arrived.Enqueue(message);
                else PreviewLink.Release(message.Port);
            }
        }) { IsBackground = true, Name = "Preview surfaces" }.Start();
    }

    // Starts View's next frame. True when there is something new to draw.
    internal bool Tick()
    {
        while (arrived.TryDequeue(out var message))
        {
            if (message.Kind == PreviewLink.Message.Hello)
            {
                if (view != 0) PreviewLink.Release(view);
                view = message.Port;
            }
            else
            {
                slots[message.Slot]?.Dispose();
                slots[message.Slot] = new Picture { Surface = message.Surface, Memory = PreviewLink.SurfaceOf(message.Port) };
                PreviewLink.Release(message.Port);
            }
        }
        if (view != 0 && !PreviewLink.SendTick(view))
        {
            PreviewLink.Release(view);
            view = 0;
            link.Reset();
            for (var slot = 0; slot < slots.Length; slot++) { slots[slot]?.Dispose(); slots[slot] = null; }
            SetLive(false);
            return true;
        }
        return link.Newest != drawn;
    }

    private void SetLive(bool value)
    {
        if (live == value) return;
        live = value;
        changed();
    }

    internal void Draw(ISkiaSharpApiLease lease, Size area)
    {
        if (TryTake() is not { } picture) return;
        var pixels = lease.SkCanvas.TotalMatrix.ScaleX;
        var target = Place(area);
        // One pixel for one needs no filter, and must not be blurred by one.
        var exact = Math.Abs(target.Width * pixels - shown.Width) < 1 && Math.Abs(target.Height * pixels - shown.Height) < 1;
        if (exact) target = target.WithWidth(shown.Width / pixels).WithHeight(shown.Height / pixels);
        var sampling = new SKSamplingOptions(exact ? SKFilterMode.Nearest : SKFilterMode.Linear);
        var source = SKRect.Create(shown.Width, shown.Height);
        var destination = SKRect.Create((float)target.X, (float)target.Y, (float)target.Width, (float)target.Height);
        if (lease.GrContext is { } gpu)
        {
            if (picture.Image == null && !TryWrap(picture, lease, gpu)) return;
            lease.SkCanvas.DrawImage(picture.Image, source, destination, sampling);
        }
        else
        {
            const uint readOnly = 1;
            IOSurfaceLock(picture.Memory, readOnly, IntPtr.Zero);
            var info = new SKImageInfo((int)IOSurfaceGetWidth(picture.Memory), (int)IOSurfaceGetHeight(picture.Memory), SKColorType.Bgra8888, SKAlphaType.Opaque);
            using (var image = SKImage.FromPixels(info, IOSurfaceGetBaseAddress(picture.Memory), (int)IOSurfaceGetBytesPerRow(picture.Memory)))
                lease.SkCanvas.DrawImage(image, source, destination, sampling);
            IOSurfaceUnlock(picture.Memory, readOnly, IntPtr.Zero);
        }
        SetLive(true);
    }

    // While View follows a change of size, its last picture keeps its proportions.
    internal Rect Place(Size area)
    {
        var frame = shown;
        if (frame.Width == 0 || area.Width <= 0) return default;
        var scale = Math.Min(area.Width / frame.Width, area.Height / frame.Height);
        var size = new Size(frame.Width * scale, frame.Height * scale);
        return new Rect(new Point(Math.Floor((area.Width - size.Width) / 2), Math.Floor((area.Height - size.Height) / 2)), size);
    }

    private Picture? TryTake()
    {
        while (true)
        {
            var newest = link.Newest;
            if (newest == 0) return null;
            var slot = (int)(newest & 0xFF);
            // The message with a new surface can still be on its way; the frame before stays valid until then.
            if (slots[slot] is not { } picture) return null;
            PreviewLink.Hold(picture.Memory);
            if (link.TryRead(newest, out var frame) && frame.Surface == picture.Surface)
            {
                CFRetain(picture.Memory);
                held.Enqueue(picture.Memory);
                while (held.Count > FramesInFlight)
                {
                    var done = held.Dequeue();
                    PreviewLink.LetGo(done);
                    CFRelease(done);
                }
                shown = frame;
                drawn = newest;
                return picture;
            }
            PreviewLink.LetGo(picture.Memory);
            if (link.Newest == newest) return null;
        }
    }

    private static bool TryWrap(Picture picture, ISkiaSharpApiLease lease, GRContext gpu)
    {
        IntPtr device;
        using (var graphics = lease.TryLeasePlatformGraphicsApi())
        {
            if (graphics?.Context is not IMetalDevice metal) return false;
            device = metal.Device;
        }
        using var pool = new Cocoa.Pool();
        const ulong bgra8 = 80;
        var (width, height) = ((int)IOSurfaceGetWidth(picture.Memory), (int)IOSurfaceGetHeight(picture.Memory));
        var descriptor = Describe(Cocoa.Class("MTLTextureDescriptor"),
            Cocoa.Selector("texture2DDescriptorWithPixelFormat:width:height:mipmapped:"), bgra8, (ulong)width, (ulong)height, false);
        picture.Texture = TextureOf(device, Cocoa.Selector("newTextureWithDescriptor:iosurface:plane:"), descriptor, picture.Memory, 0);
        if (picture.Texture == IntPtr.Zero) return false;
        picture.Backend = new GRBackendTexture(width, height, false, new GRMtlTextureInfo(picture.Texture));
        picture.Image = SKImage.FromTexture(gpu, picture.Backend, GRSurfaceOrigin.TopLeft, SKColorType.Bgra8888, SKAlphaType.Opaque);
        return picture.Image != null;
    }

    private const string Runtime = "/usr/lib/libobjc.dylib", Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation",
        Surfaces = "/System/Library/Frameworks/IOSurface.framework/IOSurface";
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Describe(IntPtr target, IntPtr selector, ulong format, ulong width, ulong height, [MarshalAs(UnmanagedType.I1)] bool mipmapped);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")]
    private static extern IntPtr TextureOf(IntPtr target, IntPtr selector, IntPtr descriptor, IntPtr surface, ulong plane);
    [DllImport(Foundation)] private static extern void CFRetain(IntPtr target);
    [DllImport(Foundation)] private static extern void CFRelease(IntPtr target);
    [DllImport(Surfaces)] private static extern nuint IOSurfaceGetWidth(IntPtr surface);
    [DllImport(Surfaces)] private static extern nuint IOSurfaceGetHeight(IntPtr surface);
    [DllImport(Surfaces)] private static extern nuint IOSurfaceGetBytesPerRow(IntPtr surface);
    [DllImport(Surfaces)] private static extern IntPtr IOSurfaceGetBaseAddress(IntPtr surface);
    [DllImport(Surfaces)] private static extern int IOSurfaceLock(IntPtr surface, uint options, IntPtr seed);
    [DllImport(Surfaces)] private static extern int IOSurfaceUnlock(IntPtr surface, uint options, IntPtr seed);
}
