using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Rendering;

namespace MajdataMac;

// While View is on screen, both programs show their frames as soon as they are ready, paced by Avalonia's
// CVDisplayLink (see PresentLikeEditor in MacWindowBridge.cs). Once this window is the only moving one, that
// link ticks unevenly and an eighth of the frames come late. A CADisplayLink of the window together with the
// layer's display sync keeps them even, but only as a pair, and not beside a View without display sync.
internal sealed unsafe class FramePacer : IRenderTimer
{
    private const string Runtime = "/usr/lib/libobjc.dylib", Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    [DllImport(Runtime)] private static extern IntPtr objc_allocateClassPair(IntPtr parent, string name, nint extra);
    [DllImport(Runtime)] private static extern void objc_registerClassPair(IntPtr type);
    [DllImport(Runtime)] private static extern byte class_addMethod(IntPtr type, IntPtr selector, delegate* unmanaged<IntPtr, IntPtr, IntPtr, void> method, string types);
    [DllImport(Runtime, EntryPoint = "objc_msgSend")] private static extern void SetRange(IntPtr link, IntPtr selector, float minimum, float maximum, float preferred);
    [DllImport(Foundation)] private static extern IntPtr CFRunLoopGetCurrent();
    [DllImport(Foundation)] private static extern void CFRunLoopRun();
    [DllImport(Foundation)] private static extern void CFRunLoopPerformBlock(IntPtr loop, IntPtr mode, IntPtr block);
    [DllImport(Foundation)] private static extern void CFRunLoopWakeUp(IntPtr loop);

    private const int CheckMilliseconds = 250, ChecksBeforeAlone = 4, ChecksAfterFailure = 40;
    private const nint Visible = 2;
    private static readonly TimeSpan silent = TimeSpan.FromMilliseconds(50), broken = TimeSpan.FromMilliseconds(500);
    private static readonly IntPtr defaultMode = Cocoa.Send(Cocoa.Text("kCFRunLoopDefaultMode"), "retain");
    private static FramePacer? current;

    private readonly IRenderTimer platform;
    private volatile Action<TimeSpan>? tick;
    private volatile bool alone;
    private long linkTicked, checkedAt, aloneSince;
    private int waited;
    private IntPtr link, loop, resume;

    private FramePacer(IRenderTimer platform) => this.platform = platform;

    // Avalonia offers no way to choose its timer. When its internals are different, everything stays as it is.
    internal static void Install()
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic;
        var loop = AvaloniaLocator.Current.GetService(typeof(IRenderLoop));
        if (loop?.GetType().GetField("_timer", any)?.GetValue(loop) is not ThreadProxyRenderTimer proxy ||
            typeof(ThreadProxyRenderTimer).GetField("_inner", any) is not { } inner || inner.GetValue(proxy) is not IRenderTimer platform) return;
        current = new FramePacer(platform);
        inner.SetValue(proxy, current);
        if (platform.Tick is { } running) current.Tick = running;
        // Beside busy programs the thread that draws would often wake too late for its frame.
        if (typeof(ThreadProxyRenderTimer).GetField("_timerThread", any)?.GetValue(proxy) is Thread drawing) drawing.Priority = ThreadPriority.Highest;
    }

    public bool RunsInBackground => platform.RunsInBackground;

    public Action<TimeSpan>? Tick
    {
        get => tick;
        set
        {
            tick = value;
            platform.Tick = value == null ? null : PlatformTick;
            if (value != null && alone) Resume();
        }
    }

    // Takes over at once whenever the window's own link is silent.
    private void PlatformTick(TimeSpan time)
    {
        if (!alone || Stopwatch.GetElapsedTime(Volatile.Read(ref linkTicked)) > silent) tick?.Invoke(time);
    }

    private void LinkTick()
    {
        if (alone && tick is { } handler)
        {
            Volatile.Write(ref linkTicked, Stopwatch.GetTimestamp());
            handler(Stopwatch.GetElapsedTime(0));
        }
        else Cocoa.Send(link, "setPaused:", true);
    }

    // Called on the UI thread for every frame of an animation.
    internal static void Check(Window window, Func<bool> viewIsVisible)
    {
        if (current is not { } pacer || Stopwatch.GetElapsedTime(pacer.checkedAt).TotalMilliseconds < CheckMilliseconds) return;
        var now = Stopwatch.GetTimestamp();
        // After a rest the link needs a moment to run again.
        if (Stopwatch.GetElapsedTime(pacer.checkedAt, now) > broken) pacer.aloneSince = now;
        pacer.checkedAt = now;
        if (window.Native?.TryGetPlatformHandle() is not Avalonia.Platform.IMacOSTopLevelPlatformHandle handle) return;
        using var pool = new Cocoa.Pool();
        var isAlone = (Cocoa.SendInteger(handle.NSWindow, "occlusionState") & Visible) != 0 && !viewIsVisible();
        if (pacer.alone && isAlone && Stopwatch.GetElapsedTime(pacer.aloneSince, now) > broken &&
            Stopwatch.GetElapsedTime(Volatile.Read(ref pacer.linkTicked), now) > broken)
        {
            isAlone = false;
            pacer.waited = -ChecksAfterFailure;
        }
        if (isAlone) pacer.waited = Math.Min(pacer.waited + 1, ChecksBeforeAlone);
        else pacer.waited = Math.Min(pacer.waited, 0);
        pacer.Change(isAlone && pacer.waited == ChecksBeforeAlone, handle, now);
    }

    private void Change(bool value, Avalonia.Platform.IMacOSTopLevelPlatformHandle handle, long now)
    {
        var layer = value || alone ? MetalLayer(Cocoa.Send(handle.NSView, "layer")) : IntPtr.Zero;
        // The software renderer has no such layer.
        value &= layer != IntPtr.Zero && (link != IntPtr.Zero || StartLink(handle.NSView));
        if (layer != IntPtr.Zero && (Cocoa.SendInteger(layer, "displaySyncEnabled") & 1) != (value ? 1 : 0)) Cocoa.Send(layer, "setDisplaySyncEnabled:", value);
        if (value == alone) return;
        alone = value;
        aloneSince = now;
        if (value) Resume();
    }

    private bool StartLink(IntPtr view)
    {
        var type = objc_allocateClassPair(Cocoa.Class("NSObject"), "MajdataFrameTarget", 0);
        class_addMethod(type, Cocoa.Selector("tick:"), &Ticked, "v@:@");
        objc_registerClassPair(type);
        link = Cocoa.Send(Cocoa.Send(view, "displayLinkWithTarget:selector:", Cocoa.Send(type, "new"), Cocoa.Selector("tick:")), "retain");
        var rate = Cocoa.SendInteger(Cocoa.Send(Cocoa.Send(view, "window"), "screen"), "maximumFramesPerSecond");
        if (link == IntPtr.Zero || rate <= 0) return false;
        SetRange(link, Cocoa.Selector("setPreferredFrameRateRange:"), rate, rate, rate);
        resume = Cocoa.GlobalBlock(&Resumed);
        // Drawing on the UI thread must not delay the ticks.
        using var ready = new ManualResetEventSlim();
        new Thread(() =>
        {
            Cocoa.Send(link, "addToRunLoop:forMode:", Cocoa.Send(Cocoa.Class("NSRunLoop"), "currentRunLoop"), defaultMode);
            loop = CFRunLoopGetCurrent();
            ready.Set();
            CFRunLoopRun();
        }) { IsBackground = true, Name = "FramePacer", Priority = ThreadPriority.Highest }.Start();
        ready.Wait();
        return true;
    }

    private void Resume()
    {
        CFRunLoopPerformBlock(loop, defaultMode, resume);
        CFRunLoopWakeUp(loop);
    }

    [UnmanagedCallersOnly] private static void Ticked(IntPtr self, IntPtr command, IntPtr sender) => current!.LinkTick();
    [UnmanagedCallersOnly] private static void Resumed(IntPtr block, IntPtr unused) => Cocoa.Send(current!.link, "setPaused:", false);

    private static IntPtr MetalLayer(IntPtr layer)
    {
        if (layer == IntPtr.Zero || (Cocoa.Send(layer, "isKindOfClass:", Cocoa.Class("CAMetalLayer")) & 1) != 0) return layer;
        var children = Cocoa.Send(layer, "sublayers");
        for (nint index = 0; children != IntPtr.Zero && index < Cocoa.SendInteger(children, "count"); index++)
            if (MetalLayer(Cocoa.SendIndex(children, "objectAtIndex:", index)) is var found && found != IntPtr.Zero) return found;
        return IntPtr.Zero;
    }
}
