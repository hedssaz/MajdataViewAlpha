using System.ComponentModel;
using System.Windows.Controls;
using Avalonia.Threading;
using NativeWindow = Avalonia.Controls.Window;

namespace System.Windows
{
    public enum WindowStyle { None, SingleBorderWindow, ThreeDBorderWindow, ToolWindow }
    public enum ResizeMode { NoResize, CanMinimize, CanResize, CanResizeWithGrip }

    // Most Edit "windows" are never shown: their content is moved into a sidebar tab. An Avalonia
    // window allocates an NSWindow as soon as it is constructed, so this one only does so in Show.
    public class Window : UserControl
    {
        private static readonly List<Window> open = [];
        internal static IReadOnlyList<Window> Open => open;
        private NativeWindow? native;
        private bool closing, closed, inDialog;
        private double? left, top;
        private double width = double.NaN, height = double.NaN;
        private string title = "";
        private WindowState state = WindowState.Normal;
        private bool topmost;
        private bool? dialogResult;

        public NativeWindow? Native => native;
        public Window? Owner { get; set; }
        public WindowIcon? Icon { get; set; }
        public WindowStyle WindowStyle { get; set; } = WindowStyle.SingleBorderWindow;
        public ResizeMode ResizeMode { get; set; } = ResizeMode.CanResize;
        public SizeToContent SizeToContent { get; set; } = SizeToContent.Manual;
        public WindowStartupLocation WindowStartupLocation { get; set; } = WindowStartupLocation.Manual;
        public bool ShowInTaskbar { get; set; } = true;
        public bool ShowActivated { get; set; } = true;
        public bool AllowsTransparency { get; set; }
        public bool IsActive => native?.IsActive == true;
        // True from the moment a close request got past the Closing handlers.
        internal bool CloseAccepted { get; private set; }

        public event EventHandler? Closed;
        public event CancelEventHandler? Closing;
        public event EventHandler? ContentRendered;
        public event EventHandler? SourceInitialized;
        public event EventHandler? LocationChanged;
        public event EventHandler? StateChanged;
        public event EventHandler? Activated;
        public event EventHandler? Deactivated;

        public string Title { get => title; set { title = value; if (native != null) native.Title = value; } }
        public bool Topmost { get => topmost; set { topmost = value; if (native != null) native.Topmost = value; } }
        public WindowState WindowState { get => native?.WindowState ?? state; set { state = value; if (native != null) native.WindowState = value; } }

        // The control fills its native window, so an explicit size belongs to that window.
        public double WindowWidth { get => Width; set => Width = value; }
        public double WindowHeight { get => Height; set => Height = value; }
        public double WindowMinWidth { get; set; }
        public double WindowMinHeight { get; set; }
        public new double Width { get => native?.Bounds.Width is > 0 and var shown ? shown : width; set { width = value; if (native != null) native.Width = value; } }
        public new double Height { get => native?.Bounds.Height is > 0 and var shown ? shown : height; set { height = value; if (native != null) native.Height = value; } }
        public new double MinWidth { get => WindowMinWidth; set { WindowMinWidth = value; if (native != null) native.MinWidth = value; } }
        public new double MinHeight { get => WindowMinHeight; set { WindowMinHeight = value; if (native != null) native.MinHeight = value; } }

        public double Left
        {
            get => native?.Position.X / native?.DesktopScaling ?? left ?? double.NaN;
            set { left = value; if (native != null) Place(); }
        }
        public double Top
        {
            get => native?.Position.Y / native?.DesktopScaling ?? top ?? double.NaN;
            set { top = value; if (native != null) Place(); }
        }
        private void Place()
        {
            var scale = native!.DesktopScaling;
            native.Position = new PixelPoint(left is { } x && !double.IsNaN(x) ? (int)(x * scale) : native.Position.X,
                top is { } y && !double.IsNaN(y) ? (int)(y * scale) : native.Position.Y);
        }

        public bool? DialogResult
        {
            get => dialogResult;
            set { dialogResult = value; if (inDialog) Close(); }
        }

        public void Show() { if (native != null) { native.Show(); return; } CreateNative(); ShowOwned(); }
        private void ShowOwned()
        {
            if (Owner?.native is { } owner) native!.Show(owner);
            else native!.Show();
        }

        public bool? ShowDialog()
        {
            CreateNative();
            var owner = Owner?.native ?? InputTracker.MainTopLevel as NativeWindow;
            var frame = new DispatcherFrame();
            native!.Closed += (_, _) => frame.Continue = false;
            inDialog = true;
            if (owner is { IsVisible: true }) _ = native.ShowDialog(owner); else native.Show();
            MajdataMac.Compat.MainLoop.Run(frame);
            inDialog = false;
            return dialogResult ?? false;
        }

        public void Hide() => native?.Hide();
        public bool Activate() { native?.Activate(); return native != null; }
        public void DragMove() { if (Input.Mouse.LastPress is { } press) native?.BeginMoveDrag(press); }

        public void Close()
        {
            if (closed || closing) return;
            if (native != null) { native.Close(); return; }
            // Hosted pages still get the WPF close sequence although no native window exists.
            closing = true;
            var request = new CancelEventArgs();
            OnClosing(request);
            closing = false;
            if (request.Cancel) return;
            CloseAccepted = closed = true;
            OnClosed(EventArgs.Empty);
        }

        protected virtual void OnClosing(CancelEventArgs e) => Closing?.Invoke(this, e);
        protected virtual void OnClosed(EventArgs e) => Closed?.Invoke(this, e);

        public NativeWindow EnsureNative() { if (native == null) CreateNative(); return native!; }

        private void CreateNative()
        {
            native = new NativeWindow
            {
                Title = title, Topmost = topmost, WindowState = state, SizeToContent = SizeToContent,
                Width = width, Height = height, MinWidth = WindowMinWidth, MinHeight = WindowMinHeight,
                ShowInTaskbar = ShowInTaskbar, ShowActivated = ShowActivated, WindowStartupLocation = WindowStartupLocation,
                CanResize = ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip,
                CanMinimize = ResizeMode != ResizeMode.NoResize,
                WindowDecorations = WindowStyle == WindowStyle.None ? WindowDecorations.None : WindowDecorations.Full,
                Content = this
            };
            if (Icon != null) native.Icon = Icon;
            if (AllowsTransparency)
            {
                native.TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
                native.Background = Brushes.Transparent;
            }
            if (left.HasValue || top.HasValue)
            {
                native.WindowStartupLocation = WindowStartupLocation.Manual;
                Place();
            }
            native.Opened += (_, _) =>
            {
                if (!open.Contains(this)) open.Add(this);
                // The first frame can precede Loaded here, but not in WPF.
                if (IsLoaded) Rendered(); else Loaded += FirstLoad;
            };
            native.Closing += (_, e) =>
            {
                closing = true;
                var request = new CancelEventArgs(e.Cancel);
                // Avalonia closes a window whose handler failed. WPF keeps it, with what is unsaved in it.
                try { OnClosing(request); }
                catch (Exception error) { request.Cancel = true; MajdataMac.Compat.MainLoop.Report(error); }
                e.Cancel = request.Cancel;
                CloseAccepted = !request.Cancel;
                closing = false;
            };
            native.Closed += (_, _) =>
            {
                closed = true;
                open.Remove(this);
                // Otherwise Avalonia would not notice that its main window or dialog is gone.
                try { OnClosed(EventArgs.Empty); }
                catch (Exception error) { MajdataMac.Compat.MainLoop.Report(error); }
            };
            native.PositionChanged += (_, _) => LocationChanged?.Invoke(this, EventArgs.Empty);
            native.Activated += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
            native.Deactivated += (_, _) => Deactivated?.Invoke(this, EventArgs.Empty);
            native.PropertyChanged += (_, e) => { if (e.Property == NativeWindow.WindowStateProperty) StateChanged?.Invoke(this, EventArgs.Empty); };
            SourceInitialized?.Invoke(this, EventArgs.Empty);
        }

        // Avalonia raises Loaded from a queue that still holds the window's children. One that a
        // handler moves would be processed twice and end up marked as not loaded.
        protected override void OnLoaded(RoutedEventArgs e) =>
            Dispatcher.UIThread.Post(() => { if (IsLoaded) base.OnLoaded(e); }, Avalonia.Threading.DispatcherPriority.Send);

        private void FirstLoad(object? sender, RoutedEventArgs e) { Loaded -= FirstLoad; Rendered(); }
        private void Rendered() => native!.RequestAnimationFrame(_ => ContentRendered?.Invoke(this, EventArgs.Empty));

        public static Window? GetWindow(Visual? element)
        {
            for (var current = element; current != null; current = Avalonia.VisualTree.VisualExtensions.GetVisualParent(current))
                if (current is Window window) return window;
            return null;
        }
    }
}
