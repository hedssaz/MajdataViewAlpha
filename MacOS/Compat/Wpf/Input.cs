using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Controls.ApplicationLifetimes;

namespace System.Windows.Input
{
    // Control is the primary modifier, Command on a Mac keyboard. The physical Control key takes
    // the place of the Windows key.
    [Flags] public enum ModifierKeys { None = 0, Alt = 1, Control = 2, Shift = 4, Windows = 8 }
    public enum CaptureMode { None, Element, SubTree }

    public static class Keyboard
    {
        public static ModifierKeys Modifiers => InputTracker.Modifiers.ToWpf();
        public static IInputElement? FocusedElement => InputTracker.FocusManager?.GetFocusedElement();
        public static bool IsKeyDown(Key key) => key switch
        {
            Key.LeftCtrl or Key.RightCtrl => Modifiers.HasFlag(ModifierKeys.Control),
            Key.LWin or Key.RWin => Modifiers.HasFlag(ModifierKeys.Windows),
            Key.LeftAlt or Key.RightAlt => Modifiers.HasFlag(ModifierKeys.Alt),
            Key.LeftShift or Key.RightShift => Modifiers.HasFlag(ModifierKeys.Shift),
            _ => InputTracker.IsPressed(key)
        };
        public static bool IsKeyUp(Key key) => !IsKeyDown(key);
        public static IInputElement? Focus(IInputElement? element)
        {
            if (element == null) ClearFocus();
            else element.Focus();
            return FocusedElement;
        }
        public static void ClearFocus() => InputTracker.FocusManager?.Focus(null, NavigationMethod.Unspecified, KeyModifiers.None);
    }

    public static class Mouse
    {
        public static readonly RoutedEvent MouseDownEvent = InputElement.PointerPressedEvent;
        public static readonly RoutedEvent MouseUpEvent = InputElement.PointerReleasedEvent;
        internal static PointerPressedEventArgs? LastPress => InputTracker.LastPress;
        public static MouseButtonState LeftButton => InputTracker.LeftPressed ? MouseButtonState.Pressed : MouseButtonState.Released;
        public static IInputElement? Captured => InputTracker.Pointer?.Pointer.Captured;
        public static bool Capture(IInputElement? element, CaptureMode mode = CaptureMode.Element)
        {
            if (InputTracker.Pointer is not { } last) return element == null;
            InputTracker.Requested = element;
            last.Pointer.Capture(element);
            return ReferenceEquals(last.Pointer.Captured, element);
        }
        public static Point GetPosition(Visual? relativeTo) => InputTracker.Pointer?.GetPosition(relativeTo) ?? default;
    }

    public static class Cursors
    {
        private static readonly Dictionary<StandardCursorType, Cursor> made = [];
        private static Cursor Get(StandardCursorType type) =>
            made.TryGetValue(type, out var cursor) ? cursor : made[type] = new Cursor(type);
        public static Cursor Arrow => Get(StandardCursorType.Arrow);
        public static Cursor Hand => Get(StandardCursorType.Hand);
        public static Cursor Cross => Get(StandardCursorType.Cross);
        public static Cursor IBeam => Get(StandardCursorType.Ibeam);
        public static Cursor Wait => Get(StandardCursorType.Wait);
        public static Cursor None => Get(StandardCursorType.None);
        public static Cursor SizeAll => Get(StandardCursorType.SizeAll);
        public static Cursor SizeWE => Get(StandardCursorType.SizeWestEast);
        public static Cursor SizeNS => Get(StandardCursorType.SizeNorthSouth);
    }

    public sealed class KeyGesture
    {
        public KeyGesture(Key key, ModifierKeys modifiers = ModifierKeys.None)
        {
            // WPF refuses a bare letter or digit, so that a shortcut cannot swallow typing.
            var bare = (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0;
            if (bare && key is >= Key.D0 and <= Key.D9 or >= Key.A and <= Key.Z && bare || key is Key.None or
                Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                throw new NotSupportedException($"Unsupported gesture: {modifiers}+{key}");
            (Key, Modifiers) = (key, modifiers);
        }
        public Key Key { get; }
        public ModifierKeys Modifiers { get; }
        public bool Matches(object? target, KeyEventArgs e) => e.Key == Key && e.KeyModifiers.ToWpf() == Modifiers;
        public static implicit operator Avalonia.Input.KeyGesture(KeyGesture gesture) => new(gesture.Key, gesture.Modifiers.ToAvalonia());
    }

    public sealed class InputBinding : KeyBinding
    {
        public InputBinding(ICommand command, KeyGesture gesture) { Command = command; Gesture = gesture; }
    }

    // Reads and writes the gesture strings WPF stores in EditorSetting.json.
    public sealed class KeyGestureConverter
    {
        private static readonly Dictionary<string, Key> names = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Esc"] = Key.Escape, ["Return"] = Key.Return, ["Enter"] = Key.Return, ["PgUp"] = Key.PageUp, ["PgDn"] = Key.PageDown,
            ["Del"] = Key.Delete, ["Ins"] = Key.Insert, ["Backspace"] = Key.Back, ["Bksp"] = Key.Back, ["Bs"] = Key.Back,
            ["Break"] = Key.Cancel, ["PrtSc"] = Key.PrintScreen
        };
        // Enum.ToString picks either name of a duplicated value, so the written one is fixed here.
        private static readonly Dictionary<Key, string> written = new()
        {
            [Key.Return] = "Return", [Key.Back] = "Backspace", [Key.Escape] = "Esc", [Key.PageUp] = "PageUp", [Key.PageDown] = "PageDown",
            [Key.OemSemicolon] = "OemSemicolon", [Key.OemQuestion] = "OemQuestion", [Key.OemTilde] = "OemTilde",
            [Key.OemOpenBrackets] = "OemOpenBrackets", [Key.OemPipe] = "OemPipe", [Key.OemCloseBrackets] = "OemCloseBrackets",
            [Key.OemQuotes] = "OemQuotes", [Key.OemBackslash] = "OemBackslash", [Key.PrintScreen] = "PrintScreen"
        };

        public object? ConvertFromString(string text)
        {
            text = text.Trim();
            var split = text.LastIndexOf('+', Math.Max(0, text.Length - 2));
            var modifiers = ModifierKeys.None;
            if (split >= 0)
                foreach (var part in text[..split].Split('+'))
                    modifiers |= part.Trim().ToUpperInvariant() switch
                    {
                        "CTRL" or "CONTROL" => ModifierKeys.Control,
                        "ALT" => ModifierKeys.Alt,
                        "SHIFT" => ModifierKeys.Shift,
                        "WIN" or "WINDOWS" => ModifierKeys.Windows,
                        _ => throw new NotSupportedException("Unsupported modifier: " + part)
                    };
            return new KeyGesture(ParseKey(text[(split + 1)..].Trim()), modifiers);
        }

        public string ConvertToString(object value)
        {
            var gesture = (KeyGesture)value;
            return Text(gesture.Modifiers) + KeyName(gesture.Key);
        }

        internal static string KeyName(Key key) =>
            key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString(CultureInfo.InvariantCulture) :
            written.GetValueOrDefault(key) ?? key.ToString();

        private static string Text(ModifierKeys modifiers) =>
            (modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") +
            (modifiers.HasFlag(ModifierKeys.Windows) ? "Windows+" : "") + (modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "");

        private static Key ParseKey(string name)
        {
            if (name.Length == 1 && char.IsAsciiDigit(name[0])) return Key.D0 + (name[0] - '0');
            if (names.TryGetValue(name, out var known)) return known;
            // Enum.TryParse accepts numbers, which are never key names.
            if (name.Length > 0 && !char.IsAsciiDigit(name[0]) && Enum.TryParse<Key>(name, true, out var key)) return key;
            throw new NotSupportedException("Unsupported key: " + name);
        }
    }
}

namespace MajdataMac.Compat
{
    public static class KeyboardMembers
    {
        public static KeyModifiers ToAvalonia(this ModifierKeys modifiers) =>
            (modifiers.HasFlag(ModifierKeys.Control) ? KeyModifiers.Meta : 0) | (modifiers.HasFlag(ModifierKeys.Alt) ? KeyModifiers.Alt : 0) |
            (modifiers.HasFlag(ModifierKeys.Shift) ? KeyModifiers.Shift : 0) | (modifiers.HasFlag(ModifierKeys.Windows) ? KeyModifiers.Control : 0);

        public static ModifierKeys ToWpf(this KeyModifiers modifiers) =>
            (modifiers.HasFlag(KeyModifiers.Meta) ? ModifierKeys.Control : 0) | (modifiers.HasFlag(KeyModifiers.Alt) ? ModifierKeys.Alt : 0) |
            (modifiers.HasFlag(KeyModifiers.Shift) ? ModifierKeys.Shift : 0) | (modifiers.HasFlag(KeyModifiers.Control) ? ModifierKeys.Windows : 0);

        extension(KeyEventArgs e)
        {
            // Avalonia never reports Key.System, so both names give the same key.
            public Key SystemKey => e.Key;
            public ModifierKeys Modifiers => e.KeyModifiers.ToWpf();
            public bool IsRepeat => InputTracker.IsRepeat;
        }
    }

    // Avalonia has no static input state. Class handlers on the top level see every event first.
    public static class InputTracker
    {
        private static readonly HashSet<Key> pressed = [];
        private static TopLevel? active;
        internal static KeyModifiers Modifiers { get; private set; }
        internal static bool LeftPressed { get; private set; }
        internal static bool IsRepeat { get; private set; }
        internal static PointerPressedEventArgs? LastPress { get; private set; }
        internal static PointerEventArgs? Pointer { get; private set; }
        // Avalonia captures the pressed element by itself, which WPF code does not expect to see.
        internal static IInputElement? Requested { private get; set; }
        internal static bool IsCapturedBy(IInputElement element) =>
            ReferenceEquals(Requested, element) && ReferenceEquals(Pointer?.Pointer.Captured, element);
        internal static bool IsPressed(Key key) => pressed.Contains(key);
        internal static IFocusManager? FocusManager => (active ?? MainTopLevel)?.FocusManager;
        internal static TopLevel? MainTopLevel => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

        [ModuleInitializer]
        internal static void Attach()
        {
            InputElement.KeyDownEvent.AddClassHandler<TopLevel>((top, e) => OnKey(top, e, true), RoutingStrategies.Tunnel, true);
            InputElement.KeyUpEvent.AddClassHandler<TopLevel>((top, e) => OnKey(top, e, false), RoutingStrategies.Tunnel, true);
            InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((top, e) => { OnPointer(top, e); LastPress = e; Requested = null; }, RoutingStrategies.Tunnel, true);
            InputElement.PointerReleasedEvent.AddClassHandler<TopLevel>((top, e) => { OnPointer(top, e); LastPress = null; }, RoutingStrategies.Tunnel, true);
            InputElement.PointerMovedEvent.AddClassHandler<TopLevel>(OnPointer, RoutingStrategies.Tunnel, true);
            InputElement.PointerWheelChangedEvent.AddClassHandler<TopLevel>(OnPointer, RoutingStrategies.Tunnel, true);
            WindowBase.IsActiveProperty.Changed.AddClassHandler<WindowBase>((window, _) =>
            {
                // Key releases go to whichever app is active, so nothing pressed here can be trusted.
                pressed.Clear();
                Modifiers = KeyModifiers.None;
                if (window.IsActive) active = window;
                else if (ReferenceEquals(active, window)) active = null;
            });
        }

        private static void OnKey(TopLevel top, KeyEventArgs e, bool down)
        {
            var own = e.Key switch
            {
                Key.LeftShift or Key.RightShift => KeyModifiers.Shift,
                Key.LeftAlt or Key.RightAlt => KeyModifiers.Alt,
                Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control,
                Key.LWin or Key.RWin => KeyModifiers.Meta,
                _ => KeyModifiers.None
            };
            Modifiers = down ? e.KeyModifiers | own : e.KeyModifiers & ~own;
            IsRepeat = down && pressed.Contains(e.Key);
            if (down) pressed.Add(e.Key); else pressed.Remove(e.Key);
            // AppKit does not send the release of a key let go while Command is held.
            if (!down && own == KeyModifiers.Meta) pressed.Clear();
            // Avalonia enters the main menu when Alt is tapped, a Windows habit that takes the focus from the text.
            if (own == KeyModifiers.Alt) e.Handled = true;
        }

        private static void OnPointer(TopLevel top, PointerEventArgs e)
        {
            Pointer = e;
            Modifiers = e.KeyModifiers;
            LeftPressed = e.Properties.IsLeftButtonPressed;
        }
    }
}
