using System.IO;
using System.Runtime.InteropServices;
using Avalonia.Input;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using MajdataCore;
using SkiaSharp;

namespace MajdataMac;

// Shows the picture of a View that has no window of its own (see PreviewLink.cs) and sends it the pointer.
//
// The picture is in a layer behind the one Avalonia draws in, and this control only leaves a hole there. The preview
// then keeps its own pace, costs no drawing here, and still lies below menus, tooltips and dragged tabs.
public sealed class EmbeddedPreview : FrameworkElement
{
    private const int Smallest = 100;

    private readonly PreviewLink link;
    private readonly PreviewLayer layer = new();
    private readonly PreviewPictures pictures;
    private (Rect Area, Size Window) placed;

    // Whether there is a picture to show.
    internal bool IsLive { get; private set; }
    internal event Action<bool>? LiveChanged;
    // The button in View's picture.
    internal event Action? FullScreenAsked;
    // Whether View is getting another chart to show. It forgets a press when that comes before the release.
    internal Func<bool>? IsLoading;
    internal bool IsPressed { get; private set; }

    internal EmbeddedPreview(AlphaSession session)
    {
        link = new PreviewLink(session);
        pictures = new PreviewPictures(link, layer, sender => sender == AlphaSession.Read(session.Id).ViewPid,
            live => Avalonia.Threading.Dispatcher.UIThread.Post(() => { IsLive = live; InvalidateVisual(); LiveChanged?.Invoke(live); }),
            () => Avalonia.Threading.Dispatcher.UIThread.Post(() => FullScreenAsked?.Invoke()));
        LayoutUpdated += (_, _) => Place();
        pacer.Tick += (_, _) => Pass();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (TopLevel.GetTopLevel(this)?.TryGetPlatformHandle() is IMacOSTopLevelPlatformHandle handle) layer.Attach(handle.NSView);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        layer.Detach();
        placed = default;
    }

    private void Place()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        var next = (new Rect(this.TranslatePoint(default, top), Bounds.Size), top.ClientSize);
        if (next == placed) return;
        placed = next;
        InvalidateVisual();
        // Square, because View cuts off the ring in any other shape, and whole points, so that View's window can have this size.
        var side = (int)(Math.Floor(Math.Min(Bounds.Width, Bounds.Height)) * top.RenderScaling);
        if (side >= Smallest) link.Wanted = (side, side);
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        if (IsLive) context.Custom(new Hole(area, placed.Window.Height, layer));
        else context.FillRectangle(Brushes.Black, area);
    }

    private sealed class Hole(Rect bounds, double windowHeight, PreviewLayer layer) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point point) => bounds.Contains(point);
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()!.Lease();
            using var paint = new SKPaint { BlendMode = SKBlendMode.Clear };
            lease.SkCanvas.DrawRect(SKRect.Create((float)bounds.Width, (float)bounds.Height), paint);
            // Now, so that the picture and the hole move in the same frame.
            var matrix = lease.SkCanvas.TotalMatrix;
            var place = new Rect(matrix.TransX / matrix.ScaleX, matrix.TransY / matrix.ScaleY, bounds.Width, bounds.Height);
            layer.Place(place.WithY(windowHeight - place.Bottom));
        }
    }

    #region Pointer

    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); Send(PreviewLink.Pointer.Move, 0, e); }

    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); Send(PreviewLink.Pointer.Move, 0, e); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Button(e) is not { } button) return;
        e.Pointer.Capture(this);
        Send(PreviewLink.Pointer.Down, button, e);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Button(e) is not { } button) return;
        Send(PreviewLink.Pointer.Up, button, e);
        e.Handled = true;
    }

    private int? Button(PointerEventArgs e) => e.GetCurrentPoint(this).Properties.PointerUpdateKind switch
    {
        PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => 0,
        PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => 1,
        _ => null
    };

    private void Send(PreviewLink.Pointer kind, int button, PointerEventArgs e)
    {
        var place = e.GetPosition(this);
        var picture = layer.Picture;
        if (!IsLive || picture.Width <= 0) return;
        waiting.Enqueue(new() { Kind = kind, Button = button,
            X = (float)((place.X - picture.X) / picture.Width), Y = (float)((place.Y - picture.Y) / picture.Height) });
        IsPressed |= kind == PreviewLink.Pointer.Down;
        if (!pacer.IsEnabled) Pass();
    }

    // View takes in everything since its last frame at once, and then knows only the last place of the pointer and one press.
    // While it is busy with a chart that would lose or shift clicks, so every press and release gets a frame of its own.
    private readonly Queue<PreviewLink.Input> waiting = new();
    private readonly Avalonia.Threading.DispatcherTimer pacer = new() { Interval = TimeSpan.FromMilliseconds(5) };
    private PreviewLink.Pointer last;
    private bool released;

    private void Pass()
    {
        if (!IsLive)
        {
            waiting.Clear();
            last = PreviewLink.Pointer.Move;
            released = true;
        }
        while (waiting.TryPeek(out var next))
        {
            if ((next.Kind != PreviewLink.Pointer.Move || last != PreviewLink.Pointer.Move) && !link.InputTaken) break;
            if (next.Kind == PreviewLink.Pointer.Down && IsLoading?.Invoke() == true) break;
            link.Send(waiting.Dequeue());
            last = next.Kind;
            if (last != PreviewLink.Pointer.Move) released = last == PreviewLink.Pointer.Up;
        }
        if (released && link.InputTaken && waiting.Count == 0) IsPressed = false;
        pacer.IsEnabled = waiting.Count > 0 || released && IsPressed;
    }

    #endregion
}

// Receives the pictures of View on a thread of its own, so that a busy UI thread does not hold up the preview.
internal sealed class PreviewPictures
{
    private readonly PreviewLink link;
    private readonly PreviewLayer layer;
    private readonly Action<bool> changed;
    private readonly (long Id, IntPtr Memory)[] slots = new (long, IntPtr)[PreviewLink.Slots];
    // The layer takes over a new picture some time after it has been told to, and needs the one before until then.
    private IntPtr current, previous;
    private uint view;
    private bool live;

    internal PreviewPictures(PreviewLink link, PreviewLayer layer, Func<int, bool> isView, Action<bool> changed, Action fullScreen)
    {
        this.link = link;
        this.layer = layer;
        this.changed = changed;
        var port = link.Listen();
        new Thread(() =>
        {
            while (true)
            {
                if (!PreviewLink.TryReceive(port, out var message)) continue;
                using var pool = new Cocoa.Pool();
                if (message.Kind == PreviewLink.Message.Finished) ShowNewest();
                else if (message.Kind == PreviewLink.Message.Gone) Forget();
                else if (message.Kind == PreviewLink.Message.FullScreen) fullScreen();
                else if (!isView(message.Sender)) PreviewLink.Release(message.Port);
                else if (message.Kind == PreviewLink.Message.Hello)
                {
                    Forget();
                    view = message.Port;
                    PreviewLink.Watch(view, port);
                }
                else Add(message);
            }
        }) { IsBackground = true, Name = "Preview", Priority = ThreadPriority.Highest }.Start();
    }

    private void Add(in PreviewLink.Received message)
    {
        ref var slot = ref slots[message.Slot];
        if (slot.Memory != IntPtr.Zero) CFRelease(slot.Memory);
        slot = (message.Surface, PreviewLink.SurfaceOf(message.Port));
        PreviewLink.Release(message.Port);
        // Unity draws for this colour space. Without a name the picture would get the more saturated one of the display.
        IOSurfaceSetValue(slot.Memory, Cocoa.Text("IOSurfaceColorSpace"), Cocoa.Text("kCGColorSpaceSRGB"));
    }

    private void ShowNewest()
    {
        while (link.Newest is var newest and not 0)
        {
            var (id, memory) = slots[newest & 0xFF];
            if (memory == IntPtr.Zero || memory == current) return;
            PreviewLink.Hold(memory);
            if (!link.TryRead(newest, out var frame) || frame.Surface != id)
            {
                // View already draws a newer picture there.
                PreviewLink.LetGo(memory);
                if (link.Newest == newest) return;
                continue;
            }
            CFRetain(memory);
            layer.Show(memory, frame);
            Drop(previous);
            previous = current;
            current = memory;
            SetLive(true);
            return;
        }
    }

    private static void Drop(IntPtr memory)
    {
        if (memory == IntPtr.Zero) return;
        PreviewLink.LetGo(memory);
        CFRelease(memory);
    }

    private void Forget()
    {
        if (view != 0) PreviewLink.Release(view);
        view = 0;
        SetLive(false);
        layer.Clear();
        Drop(previous);
        Drop(current);
        previous = current = IntPtr.Zero;
        for (var slot = 0; slot < slots.Length; slot++)
        {
            if (slots[slot].Memory != IntPtr.Zero) CFRelease(slots[slot].Memory);
            slots[slot] = default;
        }
    }

    private void SetLive(bool value)
    {
        if (live == value) return;
        live = value;
        changed(value);
    }

    private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [DllImport(Foundation)] private static extern void CFRetain(IntPtr target);
    [DllImport(Foundation)] private static extern void CFRelease(IntPtr target);
    [DllImport("/System/Library/Frameworks/IOSurface.framework/IOSurface")] private static extern void IOSurfaceSetValue(IntPtr surface, IntPtr key, IntPtr value);
}
