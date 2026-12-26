namespace MajdataMac;

// Other running programs, addressed by process id. A minimised window stays in the Dock.
internal static class RunningApp
{
    internal static bool Activate(int pid)
    {
        using var pool = new Cocoa.Pool();
        var app = Find(pid);
        if (app == IntPtr.Zero) return false;
        // From macOS 14 on, only the active program can hand activation to another one.
        if (OperatingSystem.IsMacOSVersionAtLeast(14))
            Cocoa.Send(Cocoa.Send(Cocoa.Class("NSApplication"), "sharedApplication"), "yieldActivationToApplication:", app);
        const int allWindows = 1;
        Cocoa.SendIndex(app, "activateWithOptions:", allWindows);
        return true;
    }

    // The same request as the Quit command, so the program can ask about unsaved work or refuse.
    internal static bool Quit(int pid)
    {
        using var pool = new Cocoa.Pool();
        var app = Find(pid);
        return app != IntPtr.Zero && Cocoa.Send(app, "terminate") != IntPtr.Zero;
    }

    private static IntPtr Find(int pid) =>
        Cocoa.SendIndex(Cocoa.Class("NSRunningApplication"), "runningApplicationWithProcessIdentifier:", pid);
}
