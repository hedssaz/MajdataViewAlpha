using System.Runtime.InteropServices;

namespace MajdataEdit;

// The system's colour loupe. Reading screen pixels directly would need the screen recording
// permission.
internal static unsafe class ScreenColorSampler
{
    private static IntPtr handler;
    private static IntPtr sampler;
    private static Action<Color?>? pending;

    // The colour is null when the person cancels with Escape.
    internal static void Show(Action<Color?> picked)
    {
        if (pending != null) return;
        if (handler == IntPtr.Zero) handler = MajdataMac.Cocoa.GlobalBlock(&Picked);
        pending = picked;
        using var pool = new MajdataMac.Cocoa.Pool();
        sampler = MajdataMac.Cocoa.Send(MajdataMac.Cocoa.Send(MajdataMac.Cocoa.Class("NSColorSampler"), "alloc"), "init");
        MajdataMac.Cocoa.Send(sampler, "showSamplerWithSelectionHandler:", handler);
    }

    [UnmanagedCallersOnly]
    private static void Picked(IntPtr block, IntPtr color)
    {
        Color? result = null;
        if (color != IntPtr.Zero)
        {
            var standard = MajdataMac.Cocoa.Send(color, "colorUsingColorSpace:",
                MajdataMac.Cocoa.Send(MajdataMac.Cocoa.Class("NSColorSpace"), "sRGBColorSpace"));
            if (standard != IntPtr.Zero)
                result = Color.FromRgb(Channel(standard, "redComponent"), Channel(standard, "greenComponent"), Channel(standard, "blueComponent"));
        }
        MajdataMac.Cocoa.Send(sampler, "release");
        var done = pending!;
        pending = null;
        // An exception must not unwind into AppKit.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => done(result));
    }

    private static byte Channel(IntPtr color, string name) => (byte)Math.Round(Math.Clamp(Component(color, Selector(name)), 0, 1) * 255);
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "sel_registerName")] private static extern IntPtr Selector(string name);
    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")] private static extern double Component(IntPtr target, IntPtr selector);
}
