using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Markup.Xaml;
using Avalonia.Media.TextFormatting;
using WPFLocalizeExtension.Engine;
using NativeWindow = Avalonia.Controls.Window;
using UI = Avalonia.Threading.Dispatcher;

namespace WpfCompat;

public partial class TestApp : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);
}
public partial class TestPage : Window
{
    public TestPage() => InitializeComponent();
}

internal static class Program
{
    private static int failures;
    private static readonly string repo = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(item => item.Key == "RepoRoot").Value!;

    private static void Check(string name, object? actual, object? expected)
    {
        var good = Equals(actual, expected);
        if (!good) failures++;
        Console.WriteLine(good ? $"ok    {name}" : $"FAIL  {name}: got {actual ?? "null"}, expected {expected ?? "null"}");
    }
    private static void Check(string name, bool condition) => Check(name, condition, true);
    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; } catch (T) { return true; }
    }

    // Timers only fire inside a running dispatcher frame.
    private static void Pump(int milliseconds = 0)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        UI.UIThread.RunJobs();
        if (milliseconds == 0) return;
        var frame = new Avalonia.Threading.DispatcherFrame();
        using var ticks = Avalonia.Threading.DispatcherTimer.Run(() => { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); return true; }, TimeSpan.FromMilliseconds(4));
        using var end = Avalonia.Threading.DispatcherTimer.RunOnce(() => frame.Continue = false, TimeSpan.FromMilliseconds(milliseconds));
        UI.UIThread.PushFrame(frame);
    }

    [STAThread]
    public static int Main()
    {
        var lifetime = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown };
        AppBuilder.Configure<TestApp>().UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithLifetime(lifetime);
        foreach (var test in new Action[] { Mouse, Order, Capture, Toggle, Visible, KeyRoutes, Shortcuts, Animations, KeyFrames, Resources, Localisation,
                     HostedPages, NativeWindows, FailingHandlers, Dispatching, HiddenElements, Properties, Images, Fonts, Editor, EditorClicks, FocusAfterMenus, InputMethod, DocumentSwitch, Autosave, RenderTimer, WindowGroups, Screen, EntranceCurves, EntranceRequests, EntrancePictures })
        {
            Console.WriteLine("-- " + test.Method.Name);
            test();
        }
        Console.WriteLine(failures == 0 ? "All passed" : $"{failures} failed");
        return failures == 0 ? 0 : 1;
    }

    private static NativeWindow Host(FrameworkElement content, double width = 200, double height = 200)
    {
        var window = new NativeWindow { Width = width, Height = height, Content = content };
        window.Show();
        Pump();
        return window;
    }

    private static int moved;
    private static void Moved(object sender, MouseEventArgs e) => moved++;

    private static void Mouse()
    {
        var inner = new Border { Width = 100, Height = 100, Background = Brushes.White };
        var outer = new Border { Child = inner, Background = Brushes.Black };
        var window = Host(outer);
        var at = new Point(100, 100);

        inner.MouseMove += Moved; inner.MouseMove += Moved;
        window.MouseMove(at); Check("two subscriptions", moved, 2);
        inner.MouseMove -= new MouseEventHandler(Moved); moved = 0;
        window.MouseMove(at + new Point(1, 0)); Check("an equal delegate removes one", moved, 1);
        inner.MouseMove -= Moved; moved = 0;
        window.MouseMove(at); Check("all removed", moved, 0);
        inner.PreviewMouseMove += Moved; inner.MouseMove -= Moved;
        window.MouseMove(at + new Point(2, 0)); Check("another event's handler stays", moved, 1);
        inner.PreviewMouseMove -= Moved;

        var log = new List<string>();
        var handle = "";
        void Log(string name, MouseButtonEventArgs e) { log.Add(name); if (name == handle) e.Handled = true; }
        inner.MouseDown += (_, e) => Log("inner", e);
        outer.MouseDown += (_, e) => Log("outer", e);
        inner.PreviewMouseDown += (_, e) => Log("inner preview", e);
        outer.PreviewMouseDown += (_, e) => Log("outer preview", e);
        inner.MouseLeftButtonDown += (_, e) => log.Add("left " + e.ClickCount);
        inner.PreviewMouseRightButtonDown += (_, e) => log.Add("right " + e.ChangedButton);
        void Press(Avalonia.Input.MouseButton button = Avalonia.Input.MouseButton.Left) { log.Clear(); window.MouseDown(at, button); window.MouseUp(at, button); }
        Press(); Check("tunnel then bubble", string.Join(",", log), "outer preview,inner preview,left 1,inner,outer");
        Press(Avalonia.Input.MouseButton.Right); Check("right button", string.Join(",", log), "outer preview,right Right,inner preview,inner,outer");
        handle = "outer preview";
        Press(); Check("handled while tunnelling", string.Join(",", log), "outer preview");
        handle = "inner";
        Press(Avalonia.Input.MouseButton.Right); Check("handled while bubbling", string.Join(",", log), "outer preview,right Right,inner preview,inner");
        handle = "";

        var doubles = 0;
        outer.MouseDoubleClick += (_, _) => doubles++;
        inner.MouseDown += (_, e) => e.Handled = true;
        Thread.Sleep(600);
        Press(); Check("one click is no double click", doubles, 0);
        Press(); Check("double click passes a handled press", doubles, 1);

        var deltas = new List<int>();
        inner.MouseWheel += (_, e) => deltas.Add(e.Delta);
        window.MouseWheel(at, new Vector(0, 1)); window.MouseWheel(at, new Vector(0, -1)); window.MouseWheel(at, new Vector(0, .001));
        Check("wheel units and sign", string.Join(",", deltas), "120,-120,1");
        window.Close();
    }

    private static void Order()
    {
        var box = new TextBox(); var window = Host(box); box.Focus(); var log = "";
        box.PreviewKeyDown += (_, _) => log += "1"; box.PreviewKeyDown += (_, e) => { log += "2"; e.Handled = true; }; box.PreviewKeyDown += (_, _) => log += "3";
        window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        Check("preview handlers run in the order added until one handles", log, "12");
        window.Close();
    }

    private static void Capture()
    {
        var left = new Border { Width = 50, Height = 100, Background = Brushes.White };
        var right = new Border { Width = 50, Height = 100, Background = Brushes.Black };
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Children = { left, right } };
        var window = Host(panel, 100, 100);
        int lost = 0, moves = 0; var before = true;
        right.LostMouseCapture += (_, _) => lost++;
        right.MouseMove += (_, _) => moves++;
        left.MouseDown += (_, _) => { before = left.IsMouseCaptured; right.CaptureMouse(); };
        window.MouseDown(new Point(20, 50), Avalonia.Input.MouseButton.Left);
        Check("automatic capture is not reported", before, false);
        Check("captured", right.IsMouseCaptured);
        Check("left button state", System.Windows.Input.Mouse.LeftButton, MouseButtonState.Pressed);
        window.MouseMove(new Point(21, 50)); Check("captured element gets moves", moves, 1);
        right.ReleaseMouseCapture();
        Check("released", (right.IsMouseCaptured, lost), (false, 1));
        window.MouseUp(new Point(20, 50), Avalonia.Input.MouseButton.Left);
        Check("left button released", System.Windows.Input.Mouse.LeftButton, MouseButtonState.Released);
        window.Close();
    }

    private static void Toggle()
    {
        var box = new CheckBox(); var log = "";
        RoutedEventHandler on = (_, _) => log += "+";
        box.Checked += on; box.Unchecked += (_, _) => log += "-";
        box.IsChecked = true; box.IsChecked = false; box.Checked -= on; box.IsChecked = true;
        Check("checked and unchecked", log, "+-");
    }

    private static void Visible()
    {
        var inner = new Border(); var outer = new Border { Child = inner };
        var log = "";
        DependencyPropertyChangedEventHandler handler = (_, e) => log += e.NewValue is true ? "+" : "-";
        inner.IsVisibleChanged += handler;
        var window = Host(outer);
        outer.IsVisible = false; inner.IsVisible = false; outer.IsVisible = true; inner.IsVisible = true; outer.Child = null;
        Check("effective visibility", log, "+-+-");
        inner.IsVisibleChanged -= handler; outer.Child = inner;
        Check("effective visibility removed", log, "+-+-");
        window.Close();
    }

    private static void KeyRoutes()
    {
        var box = new TextBox(); var log = "";
        var window = Host(new Border { Child = box });
        window.Activate(); box.Focus();
        ((Border)window.Content!).PreviewKeyDown += (_, e) => { log += "p" + e.Key; if (e.Key == Key.B) e.Handled = true; };
        box.KeyDown += (_, e) => log += "k" + e.Key;
        window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null); window.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
        Check("preview runs first and can stop the key", log, "pF1kF1pB");

        Check("nothing held", Keyboard.Modifiers, ModifierKeys.None);
        window.KeyPress(Key.LWin, RawInputModifiers.Meta, PhysicalKey.MetaLeft, null);
        window.KeyPress(Key.Up, RawInputModifiers.Meta, PhysicalKey.ArrowUp, null);
        Check("Command is Control", Keyboard.Modifiers, ModifierKeys.Control);
        Check("arrow is down", Keyboard.IsKeyDown(Key.Up) && Keyboard.IsKeyDown(Key.LeftCtrl));
        window.KeyRelease(Key.LWin, RawInputModifiers.None, PhysicalKey.MetaLeft, null);
        Check("releasing Command forgets the arrow", !Keyboard.IsKeyDown(Key.Up) && Keyboard.Modifiers == ModifierKeys.None);
        Check("focused", ReferenceEquals(Keyboard.FocusedElement, box));
        Keyboard.ClearFocus();
        Check("focus cleared", box.IsFocused, false);
        window.Close();
    }

    private sealed class Counter : ICommand
    {
        public int Count;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => Count++;
    }

    private static void Shortcuts()
    {
        var converter = new KeyGestureConverter();
        KeyGesture Parse(string text) => (KeyGesture)converter.ConvertFromString(text)!;
        string Show(string text) { var gesture = Parse(text); return gesture.Modifiers + "|" + gesture.Key; }
        Check("letter", Show("Ctrl+Shift+z"), "Control, Shift|Z");
        Check("digit", Show("Ctrl+1"), "Control|" + Key.D1);
        Check("punctuation", Parse("Ctrl+OemSemicolon").Key, Key.OemSemicolon);
        Check("aliases", (Parse("Control+Enter").Key, Parse("Del").Key, Parse("Esc").Key, Parse("Back").Key), (Key.Return, Key.Delete, Key.Escape, Key.Back));
        foreach (var refused in new[] { "s", "Shift+a", "5", "Hyper+A", "Ctrl+", "Ctrl+Nope", "Ctrl+77", "Ctrl+LeftShift" })
            Check("refuses " + refused, Throws<NotSupportedException>(() => converter.ConvertFromString(refused)));

        // Every stored default must survive a round trip, except those WPF refuses as well.
        var defaults = Regex.Matches(File.ReadAllText(Path.Combine(repo, "MajdataEdit/Majson.cs")), "string (\\w+Key) = \"([^\"]+)\"");
        Check("defaults found", defaults.Count > 10);
        foreach (Match item in defaults)
        {
            var text = item.Groups[2].Value;
            if (text.EndsWith("Wheel", StringComparison.Ordinal)) continue;
            if (text.Length == 1) { Check($"{item.Groups[1]} {text} is refused as in WPF", Throws<NotSupportedException>(() => Parse(text))); continue; }
            var gesture = Parse(text); var again = Parse(converter.ConvertToString(gesture));
            Check($"{item.Groups[1]} {text}", (gesture.Key, gesture.Modifiers), (again.Key, again.Modifiers));
        }

        var box = new TextBox(); var window = Host(box); box.Focus();
        var command = new Counter();
        var binding = new InputBinding(command, Parse("Ctrl+OemQuotes"));
        box.InputBindings.Add(binding);
        void Type(RawInputModifiers modifiers) => window.KeyPress(Key.OemQuotes, modifiers, PhysicalKey.Quote, "'");
        Type(RawInputModifiers.Meta); Check("Command triggers Ctrl", command.Count, 1);
        Type(RawInputModifiers.Control); Type(RawInputModifiers.Meta | RawInputModifiers.Shift); Check("other modifiers do not", command.Count, 1);
        box.InputBindings.Remove(binding); Type(RawInputModifiers.Meta); Check("binding removed", command.Count, 1);
        window.Close();
    }

    private static void Animations()
    {
        var target = new Border { Opacity = .8 };
        var window = Host(target); var completed = 0;
        var samples = new List<double>();
        var animation = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200));
        animation.Completed += (_, _) => completed++;
        target.BeginAnimation(Visual.OpacityProperty, animation);
        Check("starts at From at once", target.Opacity < .1);
        for (var step = 0; step < 6; step++) { Pump(20); samples.Add(target.Opacity); }
        Check("rises", samples.Zip(samples.Skip(1)).All(pair => pair.First < pair.Second) && samples[^1] is > .4 and < .95);
        Check("not completed early", completed, 0);
        Pump(250);
        Check("holds the end", (target.Opacity, completed), (1d, 1));
        target.Opacity = .3; Check("held value covers a local one", target.Opacity, 1d);
        target.BeginAnimation(Visual.OpacityProperty, null); Check("removal uncovers it", target.Opacity, .3);

        target.BeginAnimation(Visual.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(40)) { FillBehavior = FillBehavior.Stop });
        target.Opacity = .6; Pump(120); Check("Stop returns to the local value", target.Opacity, .6);

        var replaced = 0;
        var first = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(40)); first.Completed += (_, _) => replaced++;
        target.BeginAnimation(Visual.OpacityProperty, first);
        target.BeginAnimation(Visual.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(40)));
        Pump(120); Check("a replaced animation never completes", (target.Opacity, replaced), (0d, 0));
        target.BeginAnimation(Visual.OpacityProperty, null);

        target.BeginAnimation(Visual.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(60)) { BeginTime = TimeSpan.FromMilliseconds(100) });
        Pump(50); Check("BeginTime waits", target.Opacity, .6);
        Pump(200); Check("BeginTime then runs", target.Opacity, 1d);
        target.BeginAnimation(Visual.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(40)) { AutoReverse = true });
        Pump(150); Check("AutoReverse ends at From", target.Opacity, 0d);
        target.BeginAnimation(Visual.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(30)) { RepeatBehavior = RepeatBehavior.Forever });
        Pump(200); var still = target.Opacity; Pump(11); Check("Forever keeps running", target.Opacity != still);
        target.BeginAnimation(Visual.OpacityProperty, null);
        var shift = new TranslateTransform();
        shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(30)) { EasingFunction = new CubicEase() });
        Pump(80); Check("animates a transform", shift.X, 0d);
        window.Close();
    }

    private static void KeyFrames()
    {
        double At(DoubleAnimationUsingKeyFrames frames, double progress, double origin = 0) =>
            Math.Round((double)frames.GetCurrentValue(origin, 0d, new AnimationClock { CurrentProgress = progress }), 4);
        var line = new DoubleAnimationUsingKeyFrames { KeyFrames = {
            new LinearDoubleKeyFrame(10, TimeSpan.FromSeconds(1)), new DiscreteDoubleKeyFrame(20, TimeSpan.FromSeconds(2)), new LinearDoubleKeyFrame(0, TimeSpan.FromSeconds(4)) } };
        Check("length from the last frame", line.Length, TimeSpan.FromSeconds(4));
        Check("first frame starts at the origin", At(line, .125, 4), 7d);
        Check("discrete waits", (At(line, .49), At(line, .5)), (10d, 20d));
        Check("linear", At(line, .75), 10d); Check("end", At(line, 1), 0d);
        var part = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(10), KeyFrames = {
            new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)), new LinearDoubleKeyFrame(1, KeyTime.FromPercent(.1)), new LinearDoubleKeyFrame(1, KeyTime.FromPercent(1)) } };
        Check("percent times", (At(part, 0, 5), At(part, .05), At(part, .5)), (0d, .5, 1d));
        Check("spline ends", (Math.Round(new KeySpline(.4, 0, .6, 1).Progress(0), 3), Math.Round(new KeySpline(.4, 0, .6, 1).Progress(.5), 3), Math.Round(new KeySpline(.4, 0, .6, 1).Progress(1), 3)), (0d, .5, 1d));
        Check("easing", (new CubicEase { EasingMode = EasingMode.EaseIn }.Ease(.5), new CubicEase().Ease(.5), new SineEase { EasingMode = EasingMode.EaseInOut }.Ease(1)), (.125, .875, 1d));
    }

    private static void Resources()
    {
        var app = Application.Current!;
        app.Resources["Surface"] = new SolidColorBrush(Colors.Red);
        var text = new TextBlock(); text.SetResourceReference(TextBlock.ForegroundProperty, "Surface");
        Color Shown() => (text.Foreground as SolidColorBrush)?.Color ?? default;
        Check("found before attaching", Shown(), Colors.Red);
        var window = Host(text);
        Check("found when attached", Shown(), Colors.Red);
        ((SolidColorBrush)app.Resources["Surface"]!).Color = Colors.Green; Check("recoloured in place", Shown(), Colors.Green);
        app.Resources["Surface"] = new SolidColorBrush(Colors.Blue); Pump(); Check("replaced", Shown(), Colors.Blue);
        window.Resources["Surface"] = new SolidColorBrush(Colors.White); Pump(); Check("nearer scope wins", Shown(), Colors.White);
        window.Resources.Remove("Surface"); Pump(); Check("and falls back", Shown(), Colors.Blue);
        text.SetResourceReference(TextBlock.ForegroundProperty, "Later"); app.Resources["Later"] = new SolidColorBrush(Colors.Gray); Pump();
        Check("key added later", Shown(), Colors.Gray);
        Check("missing key", (text.TryFindResource("None"), Throws<InvalidOperationException>(() => text.FindResource("None"))), ((object?)null, true));

        var theme = new Avalonia.Styling.ControlTheme(typeof(Button)) { Setters = { new Avalonia.Styling.Setter(Layoutable.WidthProperty, 77d) } };
        app.Resources["DarkButton"] = theme;
        var button = new Button(); button.SetResourceReference(Control.TemplateProperty, "DarkButton");
        window.Content = button; Pump();
        Check("a template key applies its theme", (button.Theme, button.Width), (theme, 77d));
        window.Close();
    }

    private static void Localisation()
    {
        var words = LocalizeDictionary.Instance;
        words.SetCurrentThreadCulture = true;
        words.Culture = new CultureInfo("en-US");
        var page = new TestPage();
        var labels = (Page: page.FindControl<TextBlock>("Short")!, Menu: page.FindControl<TextBlock>("Named")!);
        Pump(); var english = (labels.Page.Text, labels.Menu.Text);
        Check("English", english.Item1, "Cancel");
        Check("key case is ignored", english.Item2 is { Length: > 0 } menu && !menu.StartsWith("Key:"));
        words.Culture = new CultureInfo("zh-CN"); Pump();
        Check("switches live", labels.Page.Text, "取消");
        Check("thread culture", CultureInfo.CurrentUICulture.Name, "zh-CN");
        words.Culture = new CultureInfo("ja"); Pump(); Check("switches again", labels.Page.Text != "取消" && labels.Page.Text != "Cancel");

        var used = Directory.EnumerateFiles(Path.Combine(repo, "MajdataEdit"), "*.xaml", SearchOption.AllDirectories)
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), @"\{lex:Loc (?:Key=)?(\w+)\}").Select(match => match.Groups[1].Value)).Distinct().ToArray();
        foreach (var culture in new[] { "en-US", "zh-CN", "ja" })
        {
            words.Culture = new CultureInfo(culture);
            Check($"{used.Length} XAML keys in {culture}", string.Join(",", used.Where(key => words[key].StartsWith("Key:"))), "");
        }
        words.Culture = new CultureInfo("en-US");
    }

    private static void HostedPages()
    {
        var page = new Window { Content = new TextBlock(), Title = "Hosted", Width = 320, Height = 200, Left = 5 };
        var log = ""; var refuse = true;
        page.Closing += (_, e) => { log += "c"; e.Cancel = refuse; page.Close(); };
        page.Closed += (_, _) => log += "x";
        page.Loaded += (_, _) => log += "l";
        page.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); Check("Loaded raised by hand", log, "l");
        Check("size without a native window", (page.Width, page.Height, page.Left, page.Native), (320d, 200d, 5d, (NativeWindow?)null));
        page.Close(); Check("refused", log, "lc");
        refuse = false; page.Close(); page.Close(); Check("closed once", log, "lccx");
        Check("no native window", page.Native, null);
    }

    private static void NativeWindows()
    {
        var log = ""; var refuse = true;
        var window = new Window { Content = new TextBlock { Text = "shown" }, Title = "First", Width = 300, Height = 150 };
        window.SourceInitialized += (_, _) => log += "s"; window.Loaded += (_, _) => log += "l"; window.ContentRendered += (_, _) => log += "r";
        window.Closing += (_, e) => { log += "c"; e.Cancel = refuse; }; window.Closed += (_, _) => log += "x";
        window.Show(); Pump(50);
        Check("start order", log, "slr");
        Check("size and list", (window.ActualWidth, window.ActualHeight, Application.Current!.Windows.Contains(window)), (300d, 150d, true));
        window.Title = "Second"; Check("title reaches the native window", window.Native!.Title, "Second");
        window.Close(); Pump(); Check("close refused", (log, window.CloseAccepted, window.Native.IsVisible), ("slrc", false, true));
        refuse = false; window.Native.Close(); Pump(); Check("close button", (log, window.CloseAccepted), ("slrccx", true));
        Check("removed from the list", Application.Current.Windows.Contains(window), false);

        foreach (bool? answer in new bool?[] { true, false, null })
        {
            var dialog = new Window { Content = new TextBlock() };
            dialog.Loaded += (_, _) => { if (answer is { } value) dialog.DialogResult = value; else dialog.Close(); };
            using var ticks = Avalonia.Threading.DispatcherTimer.Run(() => { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); return true; }, TimeSpan.FromMilliseconds(5));
            Check($"dialog answers {answer?.ToString() ?? "nothing"}", dialog.ShowDialog(), answer ?? false);
        }
    }

    private static void FailingHandlers()
    {
        var seen = "";
        Avalonia.Threading.DispatcherUnhandledExceptionEventHandler report = (_, e) => { seen += e.Exception.Message; e.Handled = true; };
        UI.UIThread.UnhandledException += report;

        var window = new Window { Content = new TextBlock() };
        CancelEventHandler refuse = (_, _) => throw new IOException("c");
        window.Closing += refuse; window.Closed += (_, _) => throw new IOException("x");
        window.Show(); Pump();
        window.Close(); Pump();
        Check("a failed Closing handler keeps the window", (seen, window.Native!.IsVisible), ("c", true));
        window.Closing -= refuse; window.Close(); Pump();
        Check("a failed Closed handler does not", (seen, window.Native.IsVisible), ("cx", false));

        seen = "";
        var dialog = new Window { Content = new TextBlock() };
        dialog.Loaded += (_, _) => dialog.Close(); dialog.Closed += (_, _) => throw new IOException("d");
        using (Avalonia.Threading.DispatcherTimer.Run(() => { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); return true; }, TimeSpan.FromMilliseconds(5)))
            Check("a dialog with a failed Closed handler returns", (dialog.ShowDialog(), seen), ((bool?)false, "d"));

        // An error from a native callback leaves the loop without having passed the dispatcher.
        seen = "";
        Avalonia.Threading.DispatcherUnhandledExceptionFilterEventHandler bypass = null!;
        bypass = (_, e) => { UI.UIThread.UnhandledExceptionFilter -= bypass; e.RequestCatch = false; e.Exception.Data.Clear(); };
        var frame = new Avalonia.Threading.DispatcherFrame();
        UI.UIThread.Post(() => { UI.UIThread.UnhandledExceptionFilter += bypass; throw new IOException("n"); });
        UI.UIThread.Post(() => { seen += "+"; frame.Continue = false; }, Avalonia.Threading.DispatcherPriority.Background);
        MajdataMac.Compat.MainLoop.Run(frame);
        Check("the loop reports it and goes on", seen, "n+");
        UI.UIThread.UnhandledException -= report;
    }

    private static void Dispatching()
    {
        var log = "";
        UI.UIThread.BeginInvoke(new Action(() => log += "b"), DispatcherPriority.Background);
        UI.UIThread.BeginInvoke(DispatcherPriority.Render, new Action(() => log += "r"));
        var normal = UI.UIThread.BeginInvoke(() => log += "n");
        var aborted = UI.UIThread.BeginInvoke(() => log += "a");
        Check("pending, then aborted", (normal.Status, aborted.Abort(), aborted.Status), (DispatcherOperationStatus.Pending, true, DispatcherOperationStatus.Aborted));
        Pump(); Check("priority order", (log, normal.Status, normal.Task.IsCompleted), ("nrb", DispatcherOperationStatus.Completed, true));
        DispatcherOperation native = UI.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Check("wraps InvokeAsync", (native.Status, native.Abort(), native.Status), (DispatcherOperationStatus.Pending, true, DispatcherOperationStatus.Aborted));
        Exception? seen = null;
        Avalonia.Threading.DispatcherUnhandledExceptionEventHandler watch = (_, e) => { seen = e.Exception; e.Handled = true; };
        UI.UIThread.UnhandledException += watch;
        UI.UIThread.BeginInvoke(() => throw new InvalidDataException("lost?")); Pump();
        UI.UIThread.UnhandledException -= watch;
        Check("an exception is reported", seen is InvalidDataException);
    }

    private static void HiddenElements()
    {
        var item = new Border { Width = 40, Height = 30 };
        var window = Host(new StackPanel { Children = { item } });
        item.Visibility = Visibility.Hidden; Pump();
        Check("Hidden keeps its space", (item.ActualHeight, item.Opacity, item.IsHitTestVisible, item.Visibility), (30d, 0d, false, Visibility.Hidden));
        item.Visibility = Visibility.Visible; Check("and comes back", (item.Opacity, item.IsHitTestVisible, item.Visibility), (1d, true, Visibility.Visible));
        item.Visibility = Visibility.Collapsed; Check("Collapsed", (item.IsVisible, item.Visibility), (false, Visibility.Collapsed));
        var password = new PasswordBox { Password = "secret" }; var changes = 0;
        password.PasswordChanged += (_, _) => changes++;
        ((StackPanel)window.Content!).Children.Add(password); Pump(); changes = 0; password.Password = "other"; Pump();
        Check("password box", (password.Password, password.PasswordChar, changes), ("other", '●', 1));
        var tip = new ToolTip { Content = "tip", PlacementTarget = password, IsOpen = true };
        Check("tool tip opens", ToolTip.GetIsOpen(password)); tip.IsOpen = false; Check("tool tip closes", (ToolTip.GetIsOpen(password), password.ToolTip), (false, (object?)null));
        window.Close();
    }

    private sealed class Strip : Avalonia.Controls.Panel
    {
        public static readonly DependencyProperty ShareProperty = DependencyProperty.Register("Share", typeof(double), typeof(Strip),
            new FrameworkPropertyMetadata(2d, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached("Weight", typeof(double), typeof(Strip),
            new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsParentMeasure));
        public static readonly DependencyProperty TitleProperty = DependencyProperty.Register("Title", typeof(string), typeof(Strip),
            new PropertyMetadata("", (target, e) => ((Strip)target).Log += e.NewValue));
        public string Log = ""; public int Measured;
        protected override Size MeasureOverride(Size availableSize) { Measured++; return new Size(10, 10); }
    }
    private static void Properties()
    {
        var child = new Border(); var strip = new Strip { Children = { child } };
        var window = Host(strip);
        Check("defaults", ((double)strip.GetValue(Strip.ShareProperty)!, (double)child.GetValue(Strip.WeightProperty)!), (2d, 1d));
        strip.SetValue(Strip.TitleProperty, "t"); Check("change callback", strip.Log, "t");
        var before = strip.Measured; strip.SetValue(Strip.ShareProperty, 3d); Pump(); Check("measures itself again", strip.Measured, before + 1);
        child.SetValue(Strip.WeightProperty, 3d); Pump(); Check("measures the parent again", strip.Measured, before + 2);
        window.Close();
    }

    private static void Images()
    {
        byte[] pixels = [0, 0, 255, 255, 0, 255, 0, 128, 255, 0, 0, 0, 10, 20, 30, 255];
        var source = BitmapSource.Create(2, 2, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 8);
        byte[] Read(BitmapSource image) { var copy = new byte[image.PixelWidth * image.PixelHeight * 4]; image.CopyPixels(copy, image.PixelWidth * 4, 0); return copy; }
        var straight = Read(new FormatConvertedBitmap(source, System.Windows.Media.PixelFormats.Bgra32, null, 0));
        Check("straight alpha survives", string.Join(",", straight.Take(8)) + "," + straight[11], "0,0,255,255,0,255,0,128,0");
        Check("premultiplied", string.Join(",", Read(new FormatConvertedBitmap(source, System.Windows.Media.PixelFormats.Pbgra32, null, 0)).Skip(4).Take(4)), "0,128,0,128");
        Check("cropped", string.Join(",", Read(new CroppedBitmap(source, new Int32Rect(1, 1, 1, 1)))), "10,20,30,255");
        var file = new MemoryStream(); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(source)); encoder.Save(file);
        file.Position = 0;
        var image = new BitmapImage(); image.BeginInit(); image.StreamSource = file; image.EndInit();
        Check("encoded and decoded", (image.PixelWidth, image.PixelHeight, Read(new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0))[2]), (2, 2, (byte)255));
        Check("a broken picture throws what callers catch", Throws<NotSupportedException>(() =>
        { var broken = new BitmapImage(); broken.StreamSource = new MemoryStream([1, 2, 3]); broken.EndInit(); }));
        var drawing = new DrawingGroup();
        using (var context = drawing.Open()) context.DrawRectangle(Brushes.Red, null, new Rect(20, 20, 20, 20));
        var target = new RenderTargetBitmap(40, 40, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        using (var context = target.CreateDrawingContext()) context.DrawDrawing(drawing);
        var drawn = Read(new FormatConvertedBitmap(target, System.Windows.Media.PixelFormats.Pbgra32, null, 0)); Check("a drawing keeps its place", (drawn[(10 * 40 + 10) * 4 + 3], drawn[(30 * 40 + 30) * 4 + 2]), ((byte)0, (byte)255));
    }

    private static void Fonts()
    {
        var folder = Directory.CreateTempSubdirectory("wpfcompat").FullName;
        string Copy(string name) { var target = Path.Combine(folder, name.Replace(' ', '-')); File.Copy(Path.Combine(repo, "Fonts", name), target); return target; }
        var latinFile = Copy("FOT-Seurat Pro DB.otf");
        var split = FontSplit.WithoutCharacters(latinFile, [(0x3400, 0x9FFF)]);
        Check("split once", FontSplit.WithoutCharacters(latinFile, []), split);
        var latin = System.Windows.Media.Fonts.GetFontFamilies(new Uri(folder + "/"), "./" + Path.GetFileName(split)).Single();
        var chinese = FontFileCollection.Add(Copy("MajdataUIRounded-Regular.otf")).Single();
        var whole = FontFileCollection.Add(latinFile).Single();
        string Used(string text, FontFamily family)
        {
            var layout = new TextLayout(text, new Typeface(family), 20, Brushes.White);
            return string.Join("|", layout.TextLines.SelectMany(line => line.TextRuns).OfType<ShapedTextRun>()
                .Select(run => run.Text + "=" + (run.GlyphRun.GlyphTypeface.FamilyName.Contains("Majdata") ? "CJK" : "Latin")));
        }
        Check("without the split Seurat keeps Han characters", Used("A日", new FontFamily($"{whole}, {chinese}")).Contains("CJK"), false);
        Check("with it they come from the Chinese font", Used("AB谱日あ1。", new FontFamily($"{latin}, {chinese}")), "AB=Latin|谱日=CJK|あ1。=Latin");
        var bold = new TextLayout("A日", new Typeface(new FontFamily($"{latin}, {chinese}"), FontStyle.Normal, FontWeight.Bold), 20, Brushes.White);
        Check("bold resolves too", bold.TextLines.SelectMany(line => line.TextRuns).OfType<ShapedTextRun>().Count(), 2);
        Directory.Delete(folder, true);
    }

    private static void Editor()
    {
        var page = new TestPage(); page.Show(); Pump(50);
        var editor = page.FindControl<TextEditor>("Editor")!;
        editor.Text = string.Join("\n", Enumerable.Range(0, 200).Select(line => new string('x', 200) + line)); Pump(20);
        editor.ScrollToVerticalOffset(300); editor.ScrollToHorizontalOffset(40); Pump(20);
        Check("editor scrolls", (editor.VerticalOffset, editor.HorizontalOffset), (300d, 40d));
        Check("line height factor", editor.Options.LineHeightFactor, 1.02);
        editor.TextArea.Focus();
        page.Native!.KeyPress(Key.F, RawInputModifiers.Meta, PhysicalKey.F, "f"); Pump();
        Check("built-in search is gone", editor.SearchPanel is null or { IsOpened: false });
        page.Close(); Pump();
    }

    private static void EditorClicks()
    {
        var editor = new TextEditor { FontSize = 13, Background = Brushes.Black, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        var other = new TextBox();
        DockPanel.SetDock(other, Dock.Bottom);
        // Edit's scroll viewer aligns its content, which the simple theme's does not.
        var panel = new DockPanel { Children = { other, editor } };
        panel.Resources[typeof(ScrollViewer)] = new Avalonia.Styling.ControlTheme(typeof(ScrollViewer)) { Setters = { new Avalonia.Styling.Setter(
            Control.TemplateProperty, new FuncControlTemplate<ScrollViewer>((viewer, names) => new ScrollContentPresenter
            {
                Name = "PART_ContentPresenter", [!ContentPresenter.HorizontalContentAlignmentProperty] = viewer[!ContentControl.HorizontalContentAlignmentProperty]
            }.RegisterInNameScope(names))) } };
        var window = Host(panel, 400, 300);
        window.Activate();
        bool Click(double x, double y)
        {
            other.Focus();
            Thread.Sleep(5);
            window.MouseDown(new Point(x, y), Avalonia.Input.MouseButton.Left); window.MouseUp(new Point(x, y), Avalonia.Input.MouseButton.Left);
            return editor.TextArea.IsFocused;
        }
        Check("the text area fills the editor", editor.TextArea.Bounds.Width >= 380);
        Check("an empty document can be clicked", Click(300, 150));
        editor.Text = "1,2,\n3,4,5,\n6,"; Pump();
        Check("right of the text", (Click(350, 25), editor.CaretOffset), (true, 11));
        Check("below the last line", Click(350, 200));
        editor.CaretOffset = 0;
        window.MouseDown(new Point(350, 25), Avalonia.Input.MouseButton.Left); window.MouseMove(new Point(1, 5)); window.MouseUp(new Point(1, 5), Avalonia.Input.MouseButton.Left);
        Check("selecting from beside the text", editor.SelectedText, "1,2,\n3,4,5,");
        editor.WordWrap = true; Pump();
        Check("with word wrap", (Click(350, 25), editor.CaretOffset), (true, 11));
        other.Focus(); editor.Focus();
        Check("Focus reaches the text area", editor.TextArea.IsFocused);
        window.Close();
    }

    private static void FocusAfterMenus()
    {
        var text = new TextBox { Height = 30 }; var other = new TextBox { Height = 30 };
        var command = new MenuItem { Header = "Command" }; var search = new MenuItem { Header = "Search" }; search.Click += (_, _) => other.Focus();
        var inner = new MenuItem { Header = "Inner" };
        var file = new MenuItem { Header = "File", Items = { command, search, new MenuItem { Header = "More", Items = { inner } } } };
        var edit = new MenuItem { Header = "Edit", Items = { new MenuItem { Header = "Undo" } } };
        var menu = new Menu { Items = { file, edit } };
        var list = new ComboBox { Items = { "a", "b" }, SelectedIndex = 0 };
        var target = new Border { Height = 40, Background = Brushes.Gray };
        var picked = new MenuItem { Header = "Picked" }; var context = new System.Windows.Controls.ContextMenu { Items = { picked } }; target.ContextMenu = context;
        var window = Host(new StackPanel { Children = { menu, text, other, list, target } }, 400, 300);
        window.Activate();
        string Focused() => window.FocusManager!.GetFocusedElement() switch
        { null => "nothing", var item when item == text => "text", var item when item == other => "other", var item when item == list => "list", var item => item.GetType().Name };
        void Click(Visual element, Avalonia.Input.MouseButton button = Avalonia.Input.MouseButton.Left)
        {
            var top = TopLevel.GetTopLevel(element)!; var at = element.TranslatePoint(new Point(element.Bounds.Width / 2, element.Bounds.Height / 2), top)!.Value;
            top.MouseMove(at); top.MouseDown(at, button); top.MouseUp(at, button); Pump();
        }
        void Press(Key key) { window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null); window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null); Pump(); }
        void Check(string name, string expected) { Program.Check("focus after " + name, (Focused(), menu.IsOpen || context.IsOpen || list.IsDropDownOpen), (expected, false)); text.Focus(); }

        text.Focus();
        Click(file); Press(Key.Escape); Check("Escape in the menu bar", "text");
        Click(file); Press(Key.Down); Press(Key.Escape); Check("Escape in a list of the menu bar", "text");
        Click(file); Click(file); Check("a second click on the menu", "text");
        Click(file); Click(edit); Press(Key.Escape); Check("moving to another menu", "text");
        Click(file); Click(target); Check("a click elsewhere", "text");
        Click(file); Click(command); Check("a command", "text");
        Click(file); Click(search); Check("a command that moves it", "other");
        Click(target, Avalonia.Input.MouseButton.Right); Press(Key.Escape); Check("Escape in a context menu", "text");
        Click(target, Avalonia.Input.MouseButton.Right); Click(picked); Check("a context menu command", "text");
        Click(list); Press(Key.Escape); Check("Escape in a list", "text");
        Click(list); Click(list.ContainerFromIndex(1)!); Check("a choice from a list", "text"); Program.Check("the choice", list.SelectedIndex, 1);
        list.Focus(NavigationMethod.Tab); Press(Key.Space); Press(Key.Escape); Check("a list opened with the keyboard", "list");
        Click(file); text.IsVisible = false; Pump(); Press(Key.Escape); Program.Check("the element is gone, the menu too", menu.IsOpen, false);
        text.IsVisible = true; Pump(); text.Focus();
        Press(Key.LeftAlt); Check("a tap on Option", "text");
        window.Close();
    }

    private static void InputMethod()
    {
        var editor = new TextEditor { FontSize = 13, IsReadOnly = true };
        MajdataEdit.Editor.PreeditText.Attach(editor);
        var window = Host(editor, 400, 120);
        var asked = ""; Avalonia.Input.TextInput.TextInputMethodClient? client = null;
        // Avalonia listens in the same place and then asks the focused element for its client.
        Avalonia.Input.InputMethod.AddTextInputMethodClientRequeryRequestedHandler(window, (_, _) =>
        {
            var request = new Avalonia.Input.TextInput.TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
            editor.TextArea.RaiseEvent(request);
            client = request.Client;
            asked += client != null ? "+" : "-";
        });
        editor.TextArea.Focus(); editor.IsReadOnly = false;
        Check("a chart opened in the focused editor accepts an input method", asked, "+");
        double Width() { Pump(); return editor.TextArea.TextView.VisualLines[0].TextLines[0].WidthIncludingTrailingWhitespace; }
        editor.Text = "1,"; editor.CaretOffset = 2; var plain = Width();
        client!.SetPreeditText("ni hao"); Check("the composed text is shown", (Width() > plain, editor.Text), (true, "1,"));
        editor.IsReadOnly = true; Check("and leaves with the chart", (asked, Width()), ("+-", plain));
        editor.IsReadOnly = false; client.SetPreeditText("ni"); client.SetPreeditText(null);
        Check("cancelling leaves nothing behind", (asked, Width(), editor.CaretOffset, editor.Text), ("+-+", plain, 2, "1,"));

        var area = editor.TextArea;
        void Insert(string text) => area.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });
        MajdataEdit.Editor.PreeditText.Commit(area); Check("nothing composed, nothing to commit", editor.Text, "1,");
        client.SetPreeditText("ni hao"); MajdataEdit.Editor.PreeditText.Commit(area);
        Check("a command keeps what was composed", (editor.Text, Width() > plain, editor.CaretOffset), ("1,ni hao", true, 8));
        Insert("nihao"); Check("an input method that inserts it later does not double it", editor.Text, "1,ni hao");
        Insert("nihao"); Check("but only once", editor.Text, "1,ni haonihao");
        client.SetPreeditText("a"); MajdataEdit.Editor.PreeditText.Commit(area);
        window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a"); Insert("a"); Check("the next key counts", editor.Text, "1,ni haonihaoaa");
        // As in the main window: the shortcut commits before the same key press reaches the text.
        EventHandler<Avalonia.Input.KeyEventArgs> save = (_, e) => { if (e.Key != Key.S) return; e.Handled = true; MajdataEdit.Editor.PreeditText.Commit(area); };
        window.AddHandler(InputElement.KeyDownEvent, save, RoutingStrategies.Tunnel);
        editor.Text = ""; client.SetPreeditText("ni"); window.KeyPress(Key.S, RawInputModifiers.Meta, PhysicalKey.S, null);
        Insert("ni"); Check("late letters after a shortcut are not doubled", editor.Text, "ni");
        editor.Text = ""; client.SetPreeditText("ni"); window.KeyPress(Key.S, RawInputModifiers.Meta, PhysicalKey.S, null);
        client.SetPreeditText("ni"); client.SetPreeditText(null); Insert("ni"); Check("the same letters composed again count", editor.Text, "nini");
        window.RemoveHandler(InputElement.KeyDownEvent, save);
        void InsertAtOnce(object? sender, EventArgs e) { client.ResetRequested -= InsertAtOnce; Insert("ni"); }
        client.ResetRequested += InsertAtOnce;
        editor.Text = ""; client.SetPreeditText("n i"); MajdataEdit.Editor.PreeditText.Commit(area);
        Check("an input method that inserts it at once has the last word", editor.Text, "ni");
        window.Close();
    }

    private static void Autosave()
    {
        var folder = Directory.CreateTempSubdirectory("wpfcompat").FullName; var before = Environment.CurrentDirectory;
        var data = Environment.CurrentDirectory = Directory.CreateDirectory(Path.Combine(folder, "data")).FullName;
        try
        {
            var manager = MajdataEdit.AutoSaveModule.AutoSaveManager.Of(); var recoverer = new MajdataEdit.AutoSaveModule.AutoSaveRecoverer();
            void Leave(string chart, string text, bool changed)
            {
                MajdataEdit.MainWindow.maidataDir = Directory.CreateDirectory(Path.Combine(folder, chart)).FullName;
                MajdataEdit.SimaiProcess.Text = text;
                if (changed) manager.SetFileChanged();
                manager.SaveChanges();
            }
            string Saved() => string.Join(" ", recoverer.GetGlobalAutoSaves().Select(file => Path.GetFileName(file.RawPath) + "=" + File.ReadAllText(file.FileName!)).Order());
            // All within the second that the file names contain.
            Leave("first", "a", true); Leave("second", "b", true); Leave("first", "c", true);
            Check("every chart left with changes is saved under its own folder", Saved(), "first=a first=c second=b");
            Leave("second", "d", false); Check("one without changes is not", Saved(), "first=a first=c second=b");
            Check("the folder of the chart has its own", string.Join(" ", recoverer.GetLocalAutoSaves().Select(file => File.ReadAllText(file.FileName!))), "b");

            const UnixFileMode locked = UnixFileMode.UserRead | UnixFileMode.UserExecute, open = locked | UnixFileMode.UserWrite;
            var told = 0; manager.ReportFailure = _ => told++;
            var guarded = Directory.CreateDirectory(Path.Combine(folder, "guarded")).FullName;
            File.SetUnixFileMode(guarded, locked);
            Leave("guarded", "e", true); Leave("guarded", "f", true);
            Check("a write-protected chart is saved centrally, without a message", (Saved(), told), ("first=a first=c guarded=e guarded=f second=b", 0));
            foreach (var place in Directory.GetDirectories(data, "*", SearchOption.AllDirectories)) File.SetUnixFileMode(place, locked);
            Leave("guarded", "g", true); Leave("guarded", "g", false); Leave("guarded", "g", true);
            Check("no place left is reported once", (Saved(), told), ("first=a first=c guarded=e guarded=f second=b", 1));
            foreach (var place in Directory.GetDirectories(data, "*", SearchOption.AllDirectories)) File.SetUnixFileMode(place, open);
            Leave("guarded", "g", false); Check("and the changes are saved as soon as that works", Saved().Contains("guarded=g"));
            File.SetUnixFileMode(guarded, open);
            Leave("guarded", "h", true); Check("also in the folder of the chart", string.Join(" ", recoverer.GetLocalAutoSaves().Select(file => File.ReadAllText(file.FileName!))), "h");
        }
        finally { Environment.CurrentDirectory = before; Directory.Delete(folder, true); }
    }

    // FramePacer.cs finds these by name and does nothing when one is missing, which only a slower waveform would show.
    private static void RenderTimer()
    {
        Type? Field(string type, string name) => typeof(Visual).Assembly.GetType("Avalonia.Rendering." + type)?.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType;
        Check("the render loop holds its timer", Field("DefaultRenderLoop", "_timer")?.Name, "IRenderTimer");
        Check("the timer holds the platform's", Field("ThreadProxyRenderTimer", "_inner")?.Name, "IRenderTimer");
        Check("and its thread", Field("ThreadProxyRenderTimer", "_timerThread"), typeof(Thread));
    }

    private static void DocumentSwitch()
    {
        var editor = new TextEditor { FontSize = 13, WordWrap = false };
        MajdataEdit.Editor.PreeditText.Attach(editor);
        var window = Host(editor, 400, 120);
        var request = new Avalonia.Input.TextInput.TextInputMethodClientRequestedEventArgs { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
        editor.TextArea.RaiseEvent(request);
        var client = request.Client!;
        // macOS reads all three as soon as one of them changes.
        var around = ""; var reads = 0;
        void Read(object? sender, EventArgs e) { reads++; around = client.SurroundingText + "|" + client.Selection.Start + "|" + (client.CursorRectangle.Height > 0); }
        client.SurroundingTextChanged += Read; client.SelectionChanged += Read; client.CursorRectangleChanged += Read;

        var lengthy = new TextDocument(string.Join("\n", Enumerable.Range(1, 31).Select(line => $"line {line}")));
        var brief = new TextDocument("one\ntwo");
        void ToTheEnd() { editor.Document = lengthy; Pump(); editor.CaretOffset = lengthy.TextLength; editor.ScrollToEnd(); Pump(); }
        ToTheEnd();
        Check("caret in the last line", (around, editor.VerticalOffset > 0), ("line 31|7|True", true));
        reads = 0; editor.Document = brief; Pump();
        Check("a shorter document", (editor.CaretOffset, around, reads > 0), (0, "one|0|True", true));
        ToTheEnd(); client.SetPreeditText("ni"); Pump(); editor.Document = brief; Pump();
        Check("while composing", around, "one|0|True");
        ToTheEnd(); editor.SelectAll(); editor.Document = brief; Pump(); Check("with everything selected", around, "one|0|True");
        ToTheEnd(); editor.Document = new TextDocument(); Pump(); Check("an empty document", around, "|0|True");
        ToTheEnd(); editor.Document = null; Check("no document", client.SurroundingText, "");
        ToTheEnd(); lengthy.Text = "short"; Pump(); Check("shorter text", around.StartsWith("short|"));
        lengthy.UndoStack.Undo(); Pump(); Check("undone", client.SurroundingText.StartsWith("line "));
        window.Close();
    }

    private static void WindowGroups()
    {
        var home = Environment.GetEnvironmentVariable("HOME");
        var folder = Directory.CreateTempSubdirectory("wpfcompat");
        Environment.SetEnvironmentVariable("HOME", folder.FullName);
        try
        {
            // One process stands in for every editor; nobody answers its pipe.
            using var self = Process.GetCurrentProcess();
            MajdataCore.AlphaSession Open() { var session = MajdataCore.AlphaSession.Create(); session.Register(false, self); return session; }
            var first = Open(); var second = Open();
            var console = new MajdataSessionUi.MultiControlWindow();
            console.Show(); Pump(100);
            string Listed() => string.Join(",", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(console).OfType<CheckBox>().Select(box => box.Content));
            void Refresh() { Pump(3300); Pump(1000); }
            // Their numbers depend on the ports other running editors hold.
            Check("lists the open pairs", Listed(), $"{first.Label},{second.Label}");
            var third = Open(); Refresh(); Check("a pair opened", Listed(), $"{first.Label},{second.Label},{third.Label}");
            Directory.Delete(second.DirectoryPath, true); Refresh(); Check("a pair closed", Listed(), $"{first.Label},{third.Label}");
            Directory.CreateDirectory(Path.Combine(MajdataCore.AlphaSession.Root, "RoomCache")); var errors = 0;
            EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> count = (_, e) => { if (e.Exception is FormatException) errors++; };
            AppDomain.CurrentDomain.FirstChanceException += count; var sessions = MajdataCore.AlphaSession.List().Count; AppDomain.CurrentDomain.FirstChanceException -= count;
            Check("the caches beside the sessions are not read as sessions", (sessions, errors), (2, 0));
            console.Close();
        }
        finally { Environment.SetEnvironmentVariable("HOME", home); folder.Delete(true); }
    }

    private static void Screen()
    {
        var area = SystemParameters.WorkArea;
        Check("work area inside the screen", area.Width > 300 && area.Y >= 0 && area.Bottom <= SystemParameters.PrimaryScreenHeight && SystemParameters.PrimaryScreenWidth >= area.Width);
        using var pool = new Cocoa.Pool();
        Check("file type class is loaded", Cocoa.Class("UTType") != IntPtr.Zero && Cocoa.Class("NSOpenPanel") != IntPtr.Zero);
    }

    // The formulas of the Windows original in MajdataEdit/StartupPresentation.cs.
    private static void EntranceCurves()
    {
        const double rebound = 2.4;
        var times = Enumerable.Range(0, 101).Select(step => step / 100d).ToArray();
        bool Same(MajdataEdit.EntranceMotion.Curve curve, Func<double, double> original) =>
            times.All(time => Math.Abs(curve.At(time) - original(time)) < 1e-12);
        Check("the editor grows along the original curve", Same(MajdataEdit.EntranceMotion.Smoothstep, t => t * t * (3 - 2 * t)));
        Check("View is squeezed along the original curve", Same(MajdataEdit.EntranceMotion.Squeeze, t => t * t));
        Check("both spring along the original curve", Same(MajdataEdit.EntranceMotion.Spring,
            t => 1 + (rebound + 1) * Math.Pow(t - 1, 3) + rebound * Math.Pow(t - 1, 2)));
        Check("the spring overshoots", times.Max(MajdataEdit.EntranceMotion.Spring.At) > 1.1);

        // Shadows reach from nothing to about 55 % black beside an active window.
        var worst = times.SelectMany(time => new[] { .1, .2, .3, .4, .55 }.Select(shadow =>
            Math.Abs(1 - (1 - shadow * time) * (1 - shadow * (1 - MajdataEdit.EntranceMotion.ShadowFade.At(time))) - shadow))).Max();
        Check("the shadow stays the same while the windows change places", worst < .03);

        var editor = new Rect(600, 140, 800, 600);
        var centre = MajdataEdit.EntranceMotion.Centre(editor, new Rect(-1000, 30, 1000, 900));
        Check("the editor waits in the middle of its own display", centre, new Point(-900, 140));
        var view = new Rect(100, 140, 500, 600);
        Check("the squeeze moves View by a tenth of its width", Math.Abs(MajdataEdit.EntranceMotion.Squeezed(view, 350) * 250 - 50) < 1e-9);
        Check("the squeeze never passes View's place", MajdataEdit.EntranceMotion.Squeezed(view, 110), 1d);
        Check("View already in its place", MajdataEdit.EntranceMotion.Squeezed(view, 100), 0d);
    }

    private static void EntranceRequests()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        var request = MajdataCore.MacEntrance.ShowRequest(1234.5, .1);
        double At(double now) => Math.Round(MajdataCore.MacEntrance.Visibility(request, now), 6);
        Check("View stays hidden until its time", At(1234.4), 0d);
        Check("View fades in", At(1234.55), .5);
        Check("View is visible afterwards", At(1300), 1d);
        var capture = MajdataCore.MacEntrance.CaptureRequest(1234.5);
        Check("View takes its picture when nothing moves", (MajdataCore.MacEntrance.MayCapture(capture, 1234.4), MajdataCore.MacEntrance.MayCapture(capture, 1234.5)), (false, true));
        CultureInfo.CurrentCulture = culture;
        foreach (var damaged in new[] { "", "1", "x y", "1234.5 0", "1 2 3" })
            Check($"the request '{damaged}' shows View at once", MajdataCore.MacEntrance.Visibility(damaged, 0), 1d);
        var before = MajdataCore.MacEntrance.Now;
        Check("the shared clock runs in seconds", MajdataCore.MacEntrance.Now - before is >= 0 and < 1 && before > 0);
    }

    private static void EntrancePictures()
    {
        var folder = Directory.CreateTempSubdirectory("MajdataEntrance").FullName;
        var path = Path.Combine(folder, MajdataCore.MacEntrance.PictureFile);
        void Save(int missing)
        {
            using var writer = new BinaryWriter(File.Create(path));
            foreach (var value in new[] { 10.5, 20, 30, 40 }) writer.Write(value);
            foreach (var value in new[] { 2, 3, 12 }) writer.Write(value);
            writer.Write(4);
            writer.Write("icc!"u8);
            writer.Write(36);
            writer.Write(Enumerable.Range(0, 36 - missing).Select(index => (byte)index).ToArray());
        }
        Save(0);
        var picture = MajdataCore.MacWindowPicture.Read(path);
        Check("the frame of a picture arrives", (picture.X, picture.Y, picture.Width, picture.Height), (10.5, 20d, 30d, 40d));
        Check("the pixels of a picture arrive", (picture.PixelWidth, picture.PixelHeight, picture.Stride, picture.Pixels.Length, picture.Pixels[35]), (2, 3, 12, 36, (byte)35));
        picture.Write(path + "2");
        Check("a picture is written as it was read", File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(path + "2")));
        Save(1);
        Check("half a picture is refused", Throws<InvalidDataException>(() => MajdataCore.MacWindowPicture.Read(path)));
        Directory.Delete(folder, true);
    }
}
