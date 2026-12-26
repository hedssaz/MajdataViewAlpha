using System.Reflection;
using System.IO;
using System.Windows;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using MajdataCore;
using MajdataLauncher;

internal static partial class Program
{
    private static readonly string home = Path.Combine(Path.GetTempPath(), "MajdataPetTest-" + Guid.NewGuid().ToString("N"));
    private static ClassicDesktopStyleApplicationLifetime lifetime = null!;

    // Everything the launcher writes goes to a home folder of its own.
    private static void StartMac()
    {
        Directory.CreateDirectory(home);
        Environment.SetEnvironmentVariable("HOME", home);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Directory.Delete(home, true);
        Directory.CreateDirectory(LauncherService.DataDirectory);
        Check(LauncherService.DataDirectory.StartsWith(home, StringComparison.Ordinal), "the test must not touch the user's settings");
        PetFiles.Prepare();
        AlphaSession.Create();
        lifetime = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown };
        MajdataLauncher.Program.BuildAvaloniaApp().SetupWithLifetime(lifetime);
    }

    private static void PumpMac(int milliseconds)
    {
        var frame = new Avalonia.Threading.DispatcherFrame();
        using var end = Avalonia.Threading.DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
        Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
    }

    private static void CheckMac()
    {
        CheckPetFiles();
        CheckBundles();
        CheckWindow();
        CheckDrag();
    }

    private static void CheckPetFiles()
    {
        var pets = Path.Combine(LauncherService.DataDirectory, "Pets");
        Check(AppBundles.PetsFolder == pets && File.Exists(Path.Combine(pets, "uni", "spritesheet.png")), "the pets must be copied to the data folder");
        var motion = Path.Combine(pets, "uni", "motion.json");
        File.WriteAllText(motion, "{}");
        Directory.Delete(Path.Combine(pets, "盐巴"), true);
        PetFiles.Prepare();
        Check(File.ReadAllText(motion) == "{}" && !Directory.Exists(Path.Combine(pets, "盐巴")), "edited and deleted pets must stay as the user left them");
        File.Delete(Path.Combine(pets, ".bundle-version"));
        PetFiles.Prepare();
        Check(File.ReadAllText(motion) == "{}" && File.Exists(Path.Combine(pets, "盐巴", "image.webp")), "a new build must add what is missing and keep the rest");
        Console.WriteLine("PET FILES PASS");
    }

    private static void CheckBundles()
    {
        var app = Path.Combine(home, "Chosen.app");
        var program = Path.Combine(app, "Contents", "MacOS", "MajdataView");
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.WriteAllText(program, "");
        Environment.SetEnvironmentVariable("MAJDATA_VIEW", app);
        Check(AppBundles.Executable("MajdataView") == program && AppBundles.Bundle("MajdataView") == app, "a chosen bundle must resolve to its program");
        Environment.SetEnvironmentVariable("MAJDATA_VIEW", program);
        Check(AppBundles.Executable("MajdataView") == program && AppBundles.Bundle("MajdataView") == app, "a chosen program must resolve to itself");
        Environment.SetEnvironmentVariable("MAJDATA_VIEW", null);
        var plain = Path.Combine(home, "MajdataEdit");
        File.WriteAllText(plain, "");
        Environment.SetEnvironmentVariable("MAJDATA_EDIT", plain);
        Check(AppBundles.Executable("MajdataEdit") == plain && AppBundles.Bundle("MajdataEdit") == null, "a plain build folder has a program but no bundle");
        Environment.SetEnvironmentVariable("MAJDATA_EDIT", null);
        Console.WriteLine("BUNDLES PASS");
    }

    private static MainWindow Open()
    {
        var window = new MainWindow();
        lifetime.MainWindow = window.EnsureNative();
        window.Show();
        PumpMac(300);
        return window;
    }

    private static void CheckWindow()
    {
        var before = Cocoa.SendInteger(Cocoa.Send(Cocoa.Send(Cocoa.Class("NSWorkspace"), "sharedWorkspace"), "frontmostApplication"), "processIdentifier");
        var window = Open();
        var native = window.EnsureNative();
        var handle = ((IMacOSTopLevelPlatformHandle)native.TryGetPlatformHandle()!).NSWindow;
        nint Level() => Cocoa.SendInteger(handle, "level");
        Check(Level() == 3 && !native.IsActive, "the pet must float without becoming active");
        Check((Cocoa.SendInteger(handle, "_preventsActivation") & 1) == 1 && (Cocoa.SendInteger(handle, "canBecomeKeyWindow") & 1) == 0,
            "a click on the pet must never take the keyboard");
        Cocoa.SendIndex(handle, "setLevel:", 0);
        window.Hide(); PumpMac(50); window.Show(); PumpMac(200);
        Check(Level() == 3 && (Cocoa.SendInteger(handle, "canBecomeKeyWindow") & 1) == 0, "showing the pet again must restore both");
        var after = Cocoa.SendInteger(Cocoa.Send(Cocoa.Send(Cocoa.Class("NSWorkspace"), "sharedWorkspace"), "frontmostApplication"), "processIdentifier");
        Check(after != Environment.ProcessId || before == after, "showing the pet must leave the active program alone");

        var solid = typeof(MainWindow).GetMethod("IsSolid", Flags)!;
        bool Solid(double x, double y) => (bool)solid.Invoke(window, [new Point(x, y)])!;
        Check(Solid(95, 95) && Solid(95, 203), "the body and the status must take clicks");
        Check(!Solid(3, 150) && !Solid(186, 60) && !Solid(4, 212), "the empty parts must let clicks through");
        window.Close();
        Console.WriteLine("PET WINDOW PASS: floats, never activates, transparent parts pass clicks.");
    }

    // The callback runs once per display refresh and moves the window in one step.
    private static void CheckDrag()
    {
        var window = Open();
        var type = typeof(MainWindow);
        void Move(int x, int y) => type.GetMethod("SetWindowPos", Flags)!.Invoke(window, [IntPtr.Zero, IntPtr.Zero, x, y, 0, 0, 0x15u]);
        var frames = 0;
        EventHandler frame = (_, e) => { Check(e is System.Windows.Media.RenderingEventArgs, "frames must carry their time"); Move(300 + ++frames, 300); };
        CompositionTarget.Rendering += frame;
        PumpMac(500);
        CompositionTarget.Rendering -= frame;
        var seen = frames;
        PumpMac(100);
        Check(seen >= 25 && frames == seen, "dragging must follow the display and stop when released");
        Check(window.EnsureNative().Position == new PixelPoint(300 + frames, 300), "the pet must be exactly under the pointer");

        var flight = type.GetMethod("BeginFlight", Flags)!;
        flight.Invoke(window, [500d, 400d, TimeSpan.FromMilliseconds(200)]);
        PumpMac(350);
        Check(window.EnsureNative().Position == new PixelPoint(500, 400), "a flight must end on its target");
        type.GetMethod("EndFlight", Flags)!.Invoke(window, null);
        Check(window.EnsureNative().Position == new PixelPoint(300 + frames, 300), "a failed hand-over must put the pet back");
        window.Close();
        Console.WriteLine($"PET DRAG PASS: {seen} frames in half a second.");
    }
}
