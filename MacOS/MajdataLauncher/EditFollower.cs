using System.Runtime.InteropServices;
using MajdataCore;
using Avalonia.Threading;

namespace MajdataMac;

// followEditWindow in launcher.json: when the front editor's window is moved, the pet moves along
// and keeps its distance. The window list gives positions without any permission.
internal sealed class EditFollower : IDisposable
{
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    [DllImport(Graphics)] private static extern IntPtr CGWindowListCopyWindowInfo(uint option, uint window);
    [DllImport(Graphics)] private static extern IntPtr CGWindowListCreateDescriptionFromArray(IntPtr windows);
    [DllImport(Graphics)] private static extern byte CGRectMakeWithDictionaryRepresentation(IntPtr dictionary, out Bounds bounds);
    private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [DllImport(Foundation)] private static extern IntPtr CFArrayCreate(IntPtr allocator, in nint values, nint count, IntPtr callbacks);
    [DllImport(Foundation)] private static extern void CFRelease(IntPtr value);
    [StructLayout(LayoutKind.Sequential)] private readonly record struct Bounds(double X, double Y, double Width, double Height);

    private static readonly TimeSpan searchEvery = TimeSpan.FromSeconds(2), settle = TimeSpan.FromMilliseconds(400);
    private readonly System.Windows.Window pet;
    private readonly Func<bool> allowed;
    private readonly DispatcherTimer timer;
    private DateTime searched, moved;
    private nint window;
    private Bounds known;
    private PixelPoint offset, placed;
    private bool stopped, tracking;

    internal EditFollower(System.Windows.Window pet, Func<bool> allowed)
    {
        (this.pet, this.allowed) = (pet, allowed);
        timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => { if (!tracking) Step(); };
        timer.Start();
    }

    private void Step()
    {
        tracking = false;
        if (stopped) return;
        if (!allowed() || pet.Native is not { IsVisible: true } native) { window = 0; return; }
        using var pool = new Cocoa.Pool();
        if (DateTime.UtcNow - searched > searchEvery && DateTime.UtcNow - moved > settle)
        {
            searched = DateTime.UtcNow;
            var front = FrontEditor();
            if (front != window) (window, known) = (front, default);
        }
        if (window == 0 || Read(window) is not { } now) return;
        // A resize, a drag of the pet or a new window starts from the present distance.
        if (now.Width != known.Width || now.Height != known.Height || native.Position != placed)
        {
            offset = native.Position - new PixelPoint((int)now.X, (int)now.Y);
            placed = native.Position;
        }
        else if (now != known)
        {
            moved = DateTime.UtcNow;
            native.Position = Visible(native, offset + new PixelPoint((int)now.X, (int)now.Y));
            placed = native.Position;
        }
        known = now;
        if (DateTime.UtcNow - moved > settle) return;
        tracking = true;
        FrameClock.Request(Step);
    }

    // An editor pushed over the edge of the screen must not take the pet out of reach.
    private static PixelPoint Visible(Avalonia.Controls.Window native, PixelPoint wanted)
    {
        var size = new PixelSize((int)native.Width, (int)native.Height);
        var areas = native.Screens.All.Select(screen => screen.WorkingArea).ToArray();
        if (areas.Length == 0 || areas.Any(area => area.Contains(wanted + new PixelPoint(size.Width / 2, size.Height / 2)))) return wanted;
        return areas.Select(area => new PixelPoint(Math.Clamp(wanted.X, area.X, area.Right - size.Width), Math.Clamp(wanted.Y, area.Y, area.Bottom - size.Height)))
            .MinBy(place => { var way = place - wanted; return (long)way.X * way.X + (long)way.Y * way.Y; });
    }

    private static nint FrontEditor()
    {
        var editors = AlphaSession.List().Where(session => !session.IsBackgroundWorker && AlphaSession.IsProcess(session.EditPid, session.EditStart))
            .Select(session => session.EditPid).ToHashSet();
        if (editors.Count == 0) return 0;
        const uint onScreen = 1, withoutDesktop = 16;
        var list = CGWindowListCopyWindowInfo(onScreen | withoutDesktop, 0);
        if (list == IntPtr.Zero) return 0;
        try
        {
            // From front to back. Menus, tips and dialogs are smaller than any editor window.
            for (nint index = 0; index < Cocoa.SendInteger(list, "count"); index++)
            {
                var entry = Cocoa.SendIndex(list, "objectAtIndex:", index);
                if (Number(entry, "kCGWindowLayer") == 0 && editors.Contains((int)Number(entry, "kCGWindowOwnerPID")) &&
                    Frame(entry) is { Width: >= 500, Height: >= 400 }) return Number(entry, "kCGWindowNumber");
            }
            return 0;
        }
        finally { CFRelease(list); }
    }

    private static Bounds? Read(nint window)
    {
        var ids = CFArrayCreate(IntPtr.Zero, window, 1, IntPtr.Zero);
        var found = CGWindowListCreateDescriptionFromArray(ids);
        CFRelease(ids);
        if (found == IntPtr.Zero) return null;
        try { return Cocoa.SendInteger(found, "count") == 0 ? null : Frame(Cocoa.SendIndex(found, "objectAtIndex:", 0)); }
        finally { CFRelease(found); }
    }

    private static nint Number(IntPtr entry, string key) =>
        Cocoa.Send(entry, "objectForKey:", Cocoa.Text(key)) is var value && value == IntPtr.Zero ? 0 : Cocoa.SendInteger(value, "integerValue");
    private static Bounds Frame(IntPtr entry) =>
        CGRectMakeWithDictionaryRepresentation(Cocoa.Send(entry, "objectForKey:", Cocoa.Text("kCGWindowBounds")), out var bounds) != 0 ? bounds : default;

    public void Dispose() { stopped = true; timer.Stop(); }
}
