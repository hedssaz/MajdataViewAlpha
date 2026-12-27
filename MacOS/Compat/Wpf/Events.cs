using System.Runtime.CompilerServices;
using Avalonia.VisualTree;

namespace System.Windows
{
    public delegate void DependencyPropertyChangedEventHandler(object sender, DependencyPropertyChangedEventArgs e);
    public sealed record DependencyPropertyChangedEventArgs(DependencyProperty Property, object? OldValue, object? NewValue);
    public delegate void DragEventHandler(object sender, DragEventArgs e);
}

namespace System.Windows.Input
{
    public enum MouseButton { Left, Middle, Right, XButton1, XButton2 }
    public enum MouseButtonState { Released, Pressed }
    public delegate void MouseEventHandler(object sender, MouseEventArgs e);
    public delegate void MouseButtonEventHandler(object sender, MouseButtonEventArgs e);
    public delegate void MouseWheelEventHandler(object sender, MouseWheelEventArgs e);
    public delegate void KeyEventHandler(object sender, KeyEventArgs e);
    public delegate void KeyboardFocusChangedEventHandler(object sender, FocusChangedEventArgs e);

    public class MouseEventArgs(PointerEventArgs inner) : EventArgs
    {
        public PointerEventArgs Pointer => inner;
        public bool Handled { get => inner.Handled; set => inner.Handled = value; }
        public object? Source => inner.Source;
        public object? OriginalSource => inner.Source;
        public Point GetPosition(Visual? relativeTo) => inner.GetPosition(relativeTo);
        public MouseButtonState LeftButton => State(inner.Properties.IsLeftButtonPressed);
        public MouseButtonState RightButton => State(inner.Properties.IsRightButtonPressed);
        public MouseButtonState MiddleButton => State(inner.Properties.IsMiddleButtonPressed);
        private static MouseButtonState State(bool pressed) => pressed ? MouseButtonState.Pressed : MouseButtonState.Released;
    }

    public class MouseButtonEventArgs(PointerEventArgs inner, MouseButton button, int clicks) : MouseEventArgs(inner)
    {
        public MouseButton ChangedButton => button;
        public int ClickCount => clicks;
        public MouseButtonState ButtonState =>
            Pointer is PointerPressedEventArgs ? MouseButtonState.Pressed : MouseButtonState.Released;
    }

    public class MouseWheelEventArgs(PointerWheelEventArgs inner) : MouseEventArgs(inner)
    {
        // WPF reports 120 per notch. Trackpads send many small deltas, so keep the fraction.
        public double PreciseDelta => inner.Delta.Y * 120;
        public int Delta => (int)Math.Round(PreciseDelta, MidpointRounding.AwayFromZero) is not 0 and var whole ? whole : Math.Sign(PreciseDelta);
        public double DeltaX => inner.Delta.X * 120;
    }
}

namespace MajdataMac.Compat
{
    using System.Windows;
    using System.Windows.Input;
    using AvaloniaEdit.Rendering;

    // Stands in for a WPF event: `element.MouseMove += handler` reads this value, adds to it and
    // discards the result, so the operators do the subscribing.
    public readonly struct EventHook<T>(Action<T> add, Action<T> remove) where T : Delegate
    {
        public static EventHook<T> operator +(EventHook<T> hook, T handler) { hook.Subscribe(handler); return hook; }
        public static EventHook<T> operator -(EventHook<T> hook, T handler) { hook.Unsubscribe(handler); return hook; }
        private void Subscribe(T handler) => add(handler);
        private void Unsubscribe(T handler) => remove(handler);
    }

    public static class WpfEvents
    {
        private sealed record Subscription(string Name, Delegate Handler, Action Detach);
        private static readonly ConditionalWeakTable<object, List<Subscription>> subscriptions = new();

        // Delegates compare by target and method, so `-= Handler` finds what `+= Handler` added
        // although each expression creates its own instance.
        private static EventHook<T> Hook<T>(object owner, string name, Func<T, Action> attach) where T : Delegate => new(
            handler => subscriptions.GetOrCreateValue(owner).Add(new(name, handler, attach(handler))),
            handler =>
            {
                if (!subscriptions.TryGetValue(owner, out var known)) return;
                var index = known.FindLastIndex(item => item.Name == name && item.Handler.Equals(handler));
                if (index < 0) return;
                known[index].Detach();
                known.RemoveAt(index);
            });

        // Avalonia runs an element's tunnel handlers newest first; WPF runs all of them in the order
        // they were added, and the events of one button before the general one. So each element gets
        // a single Avalonia handler per route, which calls its own list.
        private sealed class Route<TArgs> where TArgs : RoutedEventArgs
        {
            internal sealed record Entry(EventHandler<TArgs> Handler, bool First, bool HandledToo);
            private readonly List<Entry> entries = [];
            internal void Raise(object? sender, TArgs e)
            {
                foreach (var entry in entries.ToArray())
                    if ((!e.Handled || entry.HandledToo) && entries.Contains(entry)) entry.Handler(sender, e);
            }
            internal Action Add(Entry entry)
            {
                var after = entry.First ? entries.FindIndex(item => !item.First) : -1;
                entries.Insert(after < 0 ? entries.Count : after, entry);
                return () => entries.Remove(entry);
            }
        }
        private static readonly ConditionalWeakTable<Interactive, Dictionary<(RoutedEvent, RoutingStrategies), object>> routes = new();

        private static Action Attach<TArgs>(Interactive element, RoutedEvent<TArgs> routed, RoutingStrategies strategy,
            EventHandler<TArgs> handler, bool first, bool handledToo) where TArgs : RoutedEventArgs
        {
            var known = routes.GetOrCreateValue(element);
            if (!known.TryGetValue((routed, strategy), out var found))
            {
                var created = new Route<TArgs>();
                known[(routed, strategy)] = found = created;
                element.AddHandler(routed, created.Raise, strategy, true);
            }
            return ((Route<TArgs>)found).Add(new(handler, first, handledToo));
        }

        private static EventHook<THandler> Hook<THandler, TArgs>(Interactive element, RoutedEvent<TArgs> routed,
            RoutingStrategies strategy, string name, Func<THandler, EventHandler<TArgs>> wrap, bool first = false, bool handledToo = false)
            where THandler : Delegate where TArgs : RoutedEventArgs =>
            Hook<THandler>(element, name, handler => Attach(element, routed, strategy, wrap(handler), first, handledToo));

        private const RoutingStrategies Bubble = RoutingStrategies.Bubble | RoutingStrategies.Direct;
        private const RoutingStrategies Tunnel = RoutingStrategies.Tunnel;

        // WPF raises MouseDoubleClick on every control of the route, even one that handled the press.
        private static EventHook<MouseButtonEventHandler> Pressed(Interactive element, RoutingStrategies strategy, MouseButton? only,
            bool doubleClick = false, [CallerMemberName] string name = "") =>
            Hook<MouseButtonEventHandler, PointerPressedEventArgs>(element, InputElement.PointerPressedEvent, strategy, name,
                handler => (sender, e) =>
                {
                    var button = Changed(e.Properties.PointerUpdateKind);
                    if (only is { } wanted && wanted != button || doubleClick && e.ClickCount != 2) return;
                    handler(sender!, new MouseButtonEventArgs(e, button, e.ClickCount));
                }, only != null || doubleClick, doubleClick);

        private static EventHook<MouseButtonEventHandler> Released(Interactive element, RoutingStrategies strategy, MouseButton? only,
            [CallerMemberName] string name = "") =>
            Hook<MouseButtonEventHandler, PointerReleasedEventArgs>(element, InputElement.PointerReleasedEvent, strategy, name,
                handler => (sender, e) =>
                {
                    var button = Changed(e.Properties.PointerUpdateKind);
                    if (only is { } wanted && wanted != button) return;
                    handler(sender!, new MouseButtonEventArgs(e, button, 1));
                }, only != null);

        private static MouseButton Changed(PointerUpdateKind kind) => kind switch
        {
            PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => MouseButton.Right,
            PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => MouseButton.Middle,
            PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton1Released => MouseButton.XButton1,
            PointerUpdateKind.XButton2Pressed or PointerUpdateKind.XButton2Released => MouseButton.XButton2,
            _ => MouseButton.Left
        };

        private static EventHook<MouseEventHandler> Move(Interactive element, RoutedEvent<PointerEventArgs> routed, RoutingStrategies strategy,
            [CallerMemberName] string name = "") =>
            Hook<MouseEventHandler, PointerEventArgs>(element, routed, strategy, name, handler => (sender, e) => handler(sender!, new MouseEventArgs(e)));

        private static EventHook<MouseWheelEventHandler> Wheel(Interactive element, RoutingStrategies strategy, [CallerMemberName] string name = "") =>
            Hook<MouseWheelEventHandler, PointerWheelEventArgs>(element, InputElement.PointerWheelChangedEvent, strategy, name,
                handler => (sender, e) => handler(sender!, new MouseWheelEventArgs(e)));

        private static EventHook<KeyEventHandler> Typed(Interactive element, RoutedEvent<KeyEventArgs> routed, [CallerMemberName] string name = "") =>
            Hook<KeyEventHandler, KeyEventArgs>(element, routed, Tunnel, name, handler => (sender, e) => handler(sender!, e));

        private static EventHook<KeyboardFocusChangedEventHandler> Focused(Interactive element, RoutedEvent<FocusChangedEventArgs> routed,
            [CallerMemberName] string name = "") =>
            Hook<KeyboardFocusChangedEventHandler, FocusChangedEventArgs>(element, routed, Bubble, name, handler => (sender, e) => handler(sender!, e));

        private static EventHook<DragEventHandler> Drag(Interactive element, RoutedEvent<DragEventArgs> routed, [CallerMemberName] string name = "") =>
            Hook<DragEventHandler, DragEventArgs>(element, routed, Bubble, name, handler => (sender, e) => handler(sender!, e));

        private static EventHook<RoutedEventHandler> Toggled(ToggleButton button, bool state, [CallerMemberName] string name = "") =>
            Hook<RoutedEventHandler, RoutedEventArgs>(button, ToggleButton.IsCheckedChangedEvent, Bubble, name,
                handler => (sender, e) => { if (button.IsChecked == state) handler(sender, e); });

        extension(InputElement element)
        {
            public EventHook<MouseButtonEventHandler> PreviewMouseDown { get => Pressed(element, Tunnel, null); set { } }
            public EventHook<MouseButtonEventHandler> PreviewMouseLeftButtonDown { get => Pressed(element, Tunnel, MouseButton.Left); set { } }
            public EventHook<MouseButtonEventHandler> PreviewMouseRightButtonDown { get => Pressed(element, Tunnel, MouseButton.Right); set { } }
            public EventHook<MouseButtonEventHandler> MouseDown { get => Pressed(element, Bubble, null); set { } }
            public EventHook<MouseButtonEventHandler> MouseLeftButtonDown { get => Pressed(element, Bubble, MouseButton.Left); set { } }
            public EventHook<MouseButtonEventHandler> MouseRightButtonDown { get => Pressed(element, Bubble, MouseButton.Right); set { } }
            public EventHook<MouseButtonEventHandler> MouseDoubleClick { get => Pressed(element, Bubble, null, true); set { } }
            public EventHook<MouseButtonEventHandler> PreviewMouseDoubleClick { get => Pressed(element, Tunnel, null, true); set { } }
            // AddHandler(Mouse.MouseDownEvent, handler, true)
            public void AddHandler(RoutedEvent routed, MouseButtonEventHandler handler, bool handledEventsToo)
            {
                if (routed == InputElement.PointerPressedEvent)
                    Attach(element, InputElement.PointerPressedEvent, Bubble, (sender, e) =>
                        handler(sender!, new MouseButtonEventArgs(e, Changed(e.Properties.PointerUpdateKind), e.ClickCount)), false, handledEventsToo);
                else if (routed == InputElement.PointerReleasedEvent)
                    Attach(element, InputElement.PointerReleasedEvent, Bubble, (sender, e) =>
                        handler(sender!, new MouseButtonEventArgs(e, Changed(e.Properties.PointerUpdateKind), 1)), false, handledEventsToo);
                else throw new NotSupportedException(routed.Name);
            }
            public EventHook<MouseButtonEventHandler> PreviewMouseUp { get => Released(element, Tunnel, null); set { } }
            public EventHook<MouseButtonEventHandler> PreviewMouseLeftButtonUp { get => Released(element, Tunnel, MouseButton.Left); set { } }
            public EventHook<MouseButtonEventHandler> PreviewMouseRightButtonUp { get => Released(element, Tunnel, MouseButton.Right); set { } }
            public EventHook<MouseButtonEventHandler> MouseUp { get => Released(element, Bubble, null); set { } }
            public EventHook<MouseButtonEventHandler> MouseLeftButtonUp { get => Released(element, Bubble, MouseButton.Left); set { } }
            public EventHook<MouseButtonEventHandler> MouseRightButtonUp { get => Released(element, Bubble, MouseButton.Right); set { } }
            public EventHook<MouseEventHandler> PreviewMouseMove { get => Move(element, InputElement.PointerMovedEvent, Tunnel); set { } }
            public EventHook<MouseEventHandler> MouseMove { get => Move(element, InputElement.PointerMovedEvent, Bubble); set { } }
            public EventHook<MouseEventHandler> MouseEnter { get => Move(element, InputElement.PointerEnteredEvent, Bubble); set { } }
            public EventHook<MouseEventHandler> MouseLeave { get => Move(element, InputElement.PointerExitedEvent, Bubble); set { } }
            public EventHook<MouseWheelEventHandler> PreviewMouseWheel { get => Wheel(element, Tunnel); set { } }
            public EventHook<MouseWheelEventHandler> MouseWheel { get => Wheel(element, Bubble); set { } }
            public EventHook<EventHandler<RoutedEventArgs>> LostMouseCapture
            {
                get => Hook<EventHandler<RoutedEventArgs>, PointerCaptureLostEventArgs>(element, InputElement.PointerCaptureLostEvent, Bubble,
                    "LostMouseCapture", handler => (sender, e) => handler(sender, e));
                set { }
            }
            public EventHook<KeyEventHandler> PreviewKeyDown { get => Typed(element, InputElement.KeyDownEvent); set { } }
            public EventHook<KeyEventHandler> PreviewKeyUp { get => Typed(element, InputElement.KeyUpEvent); set { } }
            public EventHook<KeyboardFocusChangedEventHandler> GotKeyboardFocus { get => Focused(element, InputElement.GotFocusEvent); set { } }
            public EventHook<KeyboardFocusChangedEventHandler> LostKeyboardFocus { get => Focused(element, InputElement.LostFocusEvent); set { } }
            public EventHook<DragEventHandler> DragEnter { get => Drag(element, DragDrop.DragEnterEvent); set { } }
            public EventHook<DragEventHandler> DragOver { get => Drag(element, DragDrop.DragOverEvent); set { } }
            public EventHook<DragEventHandler> DragLeave { get => Drag(element, DragDrop.DragLeaveEvent); set { } }
            public EventHook<DragEventHandler> Drop { get => Drag(element, DragDrop.DropEvent); set { } }

            public EventHook<DependencyPropertyChangedEventHandler> IsVisibleChanged
            {
                get => Hook<DependencyPropertyChangedEventHandler>(element, "IsVisibleChanged",
                    handler => new VisibilityWatch(element, handler).Stop);
                set { }
            }
        }

        extension(TreeView tree)
        {
            public EventHook<SelectionChangedEventHandler> SelectedItemChanged
            {
                get => Hook<SelectionChangedEventHandler>(tree, "SelectedItemChanged",
                    handler => { tree.SelectionChanged += handler; return () => tree.SelectionChanged -= handler; });
                set { }
            }
        }

        extension(TextView view)
        {
            public EventHook<MouseEventHandler> MouseHover
            {
                get => Hook<MouseEventHandler>(view, "MouseHover", handler =>
                {
                    EventHandler<PointerEventArgs> wrapper = (sender, e) => handler(sender!, new MouseEventArgs(e));
                    view.PointerHover += wrapper;
                    return () => view.PointerHover -= wrapper;
                });
                set { }
            }
            public EventHook<MouseEventHandler> MouseHoverStopped
            {
                get => Hook<MouseEventHandler>(view, "MouseHoverStopped", handler =>
                {
                    EventHandler<PointerEventArgs> wrapper = (sender, e) => handler(sender!, new MouseEventArgs(e));
                    // The editor sends the arguments of the hover again, so they may already be handled.
                    view.AddHandler(TextView.PointerHoverStoppedEvent, wrapper, handledEventsToo: true);
                    return () => view.RemoveHandler(TextView.PointerHoverStoppedEvent, wrapper);
                });
                set { }
            }
        }

        extension(ToggleButton button)
        {
            public EventHook<RoutedEventHandler> Checked { get => Toggled(button, true); set { } }
            public EventHook<RoutedEventHandler> Unchecked { get => Toggled(button, false); set { } }
        }

        // WPF reports whether the element is really on screen, so its ancestors count as well.
        private sealed class VisibilityWatch
        {
            private readonly Visual element;
            private readonly DependencyPropertyChangedEventHandler handler;
            private readonly List<Visual> watched = [];
            private bool visible;

            public VisibilityWatch(Visual element, DependencyPropertyChangedEventHandler handler)
            {
                (this.element, this.handler) = (element, handler);
                element.AttachedToVisualTree += Attached;
                element.DetachedFromVisualTree += Detached;
                Watch();
                visible = Current;
            }
            private bool Current => watched.Count > 0 && watched.TrueForAll(item => item.IsVisible);
            private void Watch()
            {
                if (!element.IsAttachedToVisualTree()) return;
                watched.AddRange(element.GetSelfAndVisualAncestors());
                foreach (var item in watched) item.PropertyChanged += Changed;
            }
            private void Unwatch()
            {
                foreach (var item in watched) item.PropertyChanged -= Changed;
                watched.Clear();
            }
            private void Attached(object? sender, VisualTreeAttachmentEventArgs e) { Unwatch(); Watch(); Report(); }
            private void Detached(object? sender, VisualTreeAttachmentEventArgs e) { Unwatch(); Report(); }
            private void Changed(object? sender, AvaloniaPropertyChangedEventArgs e) { if (e.Property == Visual.IsVisibleProperty) Report(); }
            private void Report()
            {
                if (visible == Current) return;
                visible = !visible;
                handler(element, new(Visual.IsVisibleProperty, !visible, visible));
            }
            public void Stop()
            {
                element.AttachedToVisualTree -= Attached;
                element.DetachedFromVisualTree -= Detached;
                Unwatch();
            }
        }
    }
}
