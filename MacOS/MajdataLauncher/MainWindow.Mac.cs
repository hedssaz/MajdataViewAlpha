using System.Windows;
using System.Windows.Media.Animation;
using Avalonia.Platform;
using MajdataMac;

namespace MajdataLauncher;

// The parts of the pet window that depend on the system. Positions are points from the top left of
// the primary display, in this window as in every message between the programs.
public partial class MainWindow
{
    private static readonly StyledProperty<double> flightProperty = AvaloniaProperty.Register<MainWindow, double>("Flight");
    private PixelPoint flightStart, flightEnd;
    private EditFollower? follower;
    private ClickThrough? clickThrough;

    static MainWindow() => flightProperty.Changed.AddClassHandler<MainWindow>((window, e) =>
    {
        var part = e.GetNewValue<double>();
        var way = window.flightEnd - window.flightStart;
        window.EnsureNative().Position = window.flightStart + new PixelPoint((int)Math.Round(way.X * part), (int)Math.Round(way.Y * part));
    });

    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        SourceInitialized += Window_SourceInitialized;
        Loaded += Window_Loaded;
        Closed += Window_Closed;
        PetRoot.MouseLeftButtonUp += Pet_MouseLeftButtonUp;
        PetRoot.MouseRightButtonUp += Pet_MouseRightButtonUp;
        this.MouseLeftButtonDown += (sender, e) =>
        {
            // Control and a click is the other way to open a menu here.
            if (e.Pointer.KeyModifiers.HasFlag(KeyModifiers.Control)) { PetMenuPopup.Show(PetMenu); return; }
            Window_MouseLeftButtonDown(sender, e);
            motionTimer.Start();
        };
        PetRoot.AddHandler(ContextRequestedEvent, (_, e) => { e.Handled = true; PetMenuPopup.Show(PetMenu); }, RoutingStrategies.Tunnel);
        this.IsVisibleChanged += (_, _) =>
        {
            MajdataMac.Compat.ClockEngine.Paused = Native is not { IsVisible: true };
            motionTimer.Start();
        };
        // The swing after a drag is over long before this; until the next one the timer can rest.
        motionTimer.Tick += (_, _) => { if (!petDragActive && motionClock.Elapsed.TotalSeconds - dragSampleTime > 3) motionTimer.Stop(); };
    }

    private IntPtr NativeHandle => ((IMacOSTopLevelPlatformHandle)EnsureNative().TryGetPlatformHandle()!).NSWindow;

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        PetWindow.NeverActivate(NativeHandle);
        PetWindow.PreventAppNap();
        PositionAboveTaskbar();
        follower = new EditFollower(this, () => launcher.Settings.FollowEditWindow && !petDragActive && !docking);
        clickThrough = new ClickThrough(EnsureNative(), NativeHandle, IsSolid, () => petDragActive);
        Closed += (_, _) => { follower.Dispose(); clickThrough.Dispose(); };
    }

    // Whether the pet, its bubble or its status covers this point of the window.
    private bool IsSolid(Point point)
    {
        if (Covers(StatusBorder) || SpeechBubbleHost.IsVisible && SpeechBubbleHost.Children.Any(Covers)) return true;
        if (PetImage.Source is not Avalonia.Media.Imaging.Bitmap picture || !PetImage.IsVisible) return false;
        // The picture is centred in the element at its own proportions.
        var at = this.TranslatePoint(point, PetImage);
        var scale = Math.Min(PetImage.Bounds.Width / picture.PixelSize.Width, PetImage.Bounds.Height / picture.PixelSize.Height);
        var pixel = new PixelPoint((int)Math.Floor((at.X - PetImage.Bounds.Width / 2) / scale + picture.PixelSize.Width / 2d),
            (int)Math.Floor((at.Y - PetImage.Bounds.Height / 2) / scale + picture.PixelSize.Height / 2d));
        return new PixelRect(picture.PixelSize).ContainsExclusive(pixel) && Alpha(picture, pixel) > 16;

        bool Covers(FrameworkElement element) => new Rect(element.Bounds.Size).Contains(this.TranslatePoint(point, element));
    }

    private static unsafe byte Alpha(Avalonia.Media.Imaging.Bitmap picture, PixelPoint at)
    {
        uint pixel;
        picture.CopyPixels(new PixelRect(at, new PixelSize(1, 1)), (IntPtr)(&pixel), sizeof(uint), sizeof(uint));
        // Alpha is the last byte of both layouts Skia decodes to.
        return (byte)(pixel >> 24);
    }

    private void KeepPetTopmost()
    {
        if (Native is { IsVisible: true }) PetWindow.Float(NativeHandle);
    }

    private static DpiScale ScreenDpi() => new(1, 1);

    private void BeginFlight(double left, double top, TimeSpan duration)
    {
        flightStart = EnsureNative().Position;
        flightEnd = new PixelPoint((int)Math.Round(left), (int)Math.Round(top));
        this.BeginAnimation(flightProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }
    // Leaves the window where the flight began, for the case that the editor does not take the pet.
    private void EndFlight() => this.BeginAnimation(flightProperty, null);

    // Counterparts of the Win32 calls in PetDocking.cs. None of them needs a permission.
    private static bool GetCursorPos(out DockPoint point)
    {
        var at = PetWindow.Mouse;
        point = new DockPoint { X = (int)Math.Round(at.X), Y = (int)Math.Round(at.Y) };
        return true;
    }
    private static short GetAsyncKeyState(int key) => PetWindow.LeftButtonDown ? unchecked((short)0x8000) : (short)0;
    private bool GetWindowRect(IntPtr window, out DockRect rectangle)
    {
        var at = EnsureNative().Position;
        rectangle = new DockRect { Left = at.X, Top = at.Y, Right = at.X + (int)Width, Bottom = at.Y + (int)Height };
        return true;
    }
    private void SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags) =>
        EnsureNative().Position = new PixelPoint(x, y);
}
