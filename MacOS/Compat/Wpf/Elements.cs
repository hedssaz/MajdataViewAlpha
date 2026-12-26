using System.Windows;
using System.Windows.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace System.Windows
{
    public enum Visibility { Visible, Hidden, Collapsed }
    public enum LineStackingStrategy { BlockLineHeight, MaxHeight }
    public enum FontNumeralAlignment { Normal, Proportional, Tabular }
    public class ResourceReferenceKeyNotFoundException(string message) : InvalidOperationException(message);

    public static class LogicalTreeHelper
    {
        public static DependencyObject? GetParent(DependencyObject element) => (element as StyledElement)?.Parent;
        public static System.Collections.IEnumerable GetChildren(DependencyObject element) =>
            element is ILogical logical ? logical.LogicalChildren : Array.Empty<object>();
    }

    public sealed class PresentationSource
    {
        private PresentationSource() { }
        public CompositionTarget CompositionTarget { get; } = new();
        public static PresentationSource? FromVisual(Visual element) => element.IsAttachedToVisualTree() ? new() : null;
    }
    // PointToScreen and window positions are both in points on macOS.
    public sealed class CompositionTarget
    {
        public Matrix TransformFromDevice => Matrix.Identity;
        public Matrix TransformToDevice => Matrix.Identity;
    }
}

namespace System.Windows.Documents
{
    public static class TextElement
    {
        public static readonly DependencyProperty FontFamilyProperty = Avalonia.Controls.Documents.TextElement.FontFamilyProperty;
        public static readonly DependencyProperty FontSizeProperty = Avalonia.Controls.Documents.TextElement.FontSizeProperty;
        public static readonly DependencyProperty ForegroundProperty = Avalonia.Controls.Documents.TextElement.ForegroundProperty;
    }
    public static class Typography
    {
        public static void SetNumeralAlignment(FrameworkElement element, FontNumeralAlignment value) =>
            Avalonia.Controls.Documents.TextElement.SetFontFeatures(element,
                value == FontNumeralAlignment.Tabular ? [FontFeature.Parse("tnum")] : []);
    }
}

namespace System.Windows.Automation
{
    public static class AutomationProperties
    {
        public static void SetName(FrameworkElement element, string name) => Avalonia.Automation.AutomationProperties.SetName(element, name);
    }
}

namespace MajdataMac.Compat
{
    public static class ElementMembers
    {
        // Hidden keeps its space in the layout, which IsVisible cannot express.
        private static readonly AttachedProperty<bool> hidden = AvaloniaProperty.RegisterAttached<FrameworkElement, bool>("WpfHidden", typeof(ElementMembers));
        private static readonly AttachedProperty<IDisposable[]?> hiding = AvaloniaProperty.RegisterAttached<FrameworkElement, IDisposable[]?>("WpfHiding", typeof(ElementMembers));

        static ElementMembers() => hidden.Changed.AddClassHandler<FrameworkElement>((element, e) =>
        {
            foreach (var held in element.GetValue(hiding) ?? []) held.Dispose();
            element.SetValue(hiding, e.GetNewValue<bool>()
                ? [element.SetValue(Visual.OpacityProperty, 0d, BindingPriority.Animation)!,
                   element.SetValue(InputElement.IsHitTestVisibleProperty, false, BindingPriority.Animation)!]
                : null);
        });

        extension(FrameworkElement element)
        {
            public Visibility Visibility
            {
                get => !element.IsVisible ? Visibility.Collapsed : element.GetValue(hidden) ? Visibility.Hidden : Visibility.Visible;
                set { element.IsVisible = value != Visibility.Collapsed; element.SetValue(hidden, value == Visibility.Hidden); }
            }
            public object? ToolTip { get => Avalonia.Controls.ToolTip.GetTip(element); set => Avalonia.Controls.ToolTip.SetTip(element, value); }
            public double ActualWidth => element.Bounds.Width;
            public double ActualHeight => element.Bounds.Height;
            public Size RenderSize => element.Bounds.Size;
            public bool SnapsToDevicePixels { get => element.UseLayoutRounding; set => element.UseLayoutRounding = value; }
            public object? FocusVisualStyle { get => element.FocusAdorner; 
                // Avalonia draws its default focus ring for null.
                set => element.FocusAdorner = (ITemplate<FrameworkElement>?)(value ?? ResourceMembers.Application("NoFocusAdorner")); }
            public bool AllowDrop { get => DragDrop.GetAllowDrop(element); set => DragDrop.SetAllowDrop(element, value); }
            public bool IsMouseOver => element.IsPointerOver;
            public bool IsKeyboardFocused => element.IsFocused;
            public List<KeyBinding> InputBindings => element.KeyBindings;

            public bool IsMouseCaptured => InputTracker.IsCapturedBy(element);
            public bool CaptureMouse() => Mouse.Capture(element);
            public void ReleaseMouseCapture() { if (ReferenceEquals(Mouse.Captured, element)) Mouse.Capture(null); }

            public object? TryFindResource(object key) => ResourceMembers.Lookup(element, key);
            public object FindResource(object key) => ResourceMembers.Lookup(element, key)
                ?? throw new ResourceReferenceKeyNotFoundException("Resource not found: " + key);

            public Point PointToScreen(Point point)
            {
                var pixel = Avalonia.VisualExtensions.PointToScreen(element, point);
                return new Point(pixel.X, pixel.Y);
            }
            public Point PointFromScreen(Point point) => Avalonia.VisualExtensions.PointToClient(element, new PixelPoint((int)point.X, (int)point.Y));
            public Point TranslatePoint(Point point, FrameworkElement relativeTo) =>
                Avalonia.VisualExtensions.TranslatePoint(element, point, relativeTo) ?? point;
            public void SetBinding(DependencyProperty property, BindingBase binding) => element.Bind(property, binding);
        }

        extension(StyledElement element)
        {
            // WPF control templates are control themes here, under the same resource keys.
            public void SetResourceReference(DependencyProperty property, object key)
            {
                if (property == TemplatedControl.TemplateProperty) property = StyledElement.ThemeProperty;
                element.Bind(property, new ResourceReference(element, property,
                    element.GetResourceObservable(key, value => value == AvaloniaProperty.UnsetValue ? ResourceMembers.Application(key) ?? value : value)));
            }
        }

        extension(TemplatedControl control)
        {
            public HorizontalAlignment HorizontalContentAlignment
            {
                get => control.GetValue(ContentControl.HorizontalContentAlignmentProperty);
                set => control.SetValue(ContentControl.HorizontalContentAlignmentProperty, value);
            }
            public VerticalAlignment VerticalContentAlignment
            {
                get => control.GetValue(ContentControl.VerticalContentAlignmentProperty);
                set => control.SetValue(ContentControl.VerticalContentAlignmentProperty, value);
            }
            public static DependencyProperty HorizontalContentAlignmentProperty => ContentControl.HorizontalContentAlignmentProperty;
            public static DependencyProperty VerticalContentAlignmentProperty => ContentControl.VerticalContentAlignmentProperty;
        }

        extension(Avalonia.Controls.Panel)
        {
            public static void SetZIndex(FrameworkElement element, int value) => element.ZIndex = value;
            public static int GetZIndex(FrameworkElement element) => element.ZIndex;
        }

        extension(ScrollViewer viewer)
        {
            public double HorizontalOffset => viewer.Offset.X;
            public double VerticalOffset => viewer.Offset.Y;
            public double ViewportWidth => viewer.Viewport.Width;
            public double ViewportHeight => viewer.Viewport.Height;
            public double ExtentWidth => viewer.Extent.Width;
            public double ExtentHeight => viewer.Extent.Height;
            public double ScrollableWidth => viewer.ScrollBarMaximum.X;
            public double ScrollableHeight => viewer.ScrollBarMaximum.Y;
            // Assigning Offset coerces it against the last layout, so finish a pending one first.
            public void ScrollToHorizontalOffset(double value)
            {
                viewer.UpdateLayout();
                viewer.Offset = viewer.Offset.WithX(value);
            }
            public void ScrollToVerticalOffset(double value)
            {
                viewer.UpdateLayout();
                viewer.Offset = viewer.Offset.WithY(value);
            }
        }

        extension(RoutedEventArgs e)
        {
            public object? OriginalSource => e.Source;
        }

        extension(FocusChangedEventArgs e)
        {
            public IInputElement? NewFocus => e.NewFocusedElement;
            public IInputElement? OldFocus => e.OldFocusedElement;
        }
    }

    // Setting a value ends a WPF resource reference. An Avalonia binding would stay and write the
    // resource again the next time the element is attached.
    internal sealed class ResourceReference(StyledElement element, DependencyProperty property, IObservable<object?> resource) : IObservable<object?>
    {
        public IDisposable Subscribe(IObserver<object?> observer)
        {
            var link = new Link(element, property, observer);
            link.Source = resource.Subscribe(link);
            return link;
        }

        private sealed class Link(StyledElement element, DependencyProperty property, IObserver<object?> observer) : IObserver<object?>, IDisposable
        {
            private object? published;
            private bool active, ended;
            internal IDisposable? Source;

            public void OnNext(object? value)
            {
                if (ended) return;
                // An animated value says nothing about the value underneath.
                if (active && !element.IsAnimating(property) && !Equals(element.GetValue(property), published))
                {
                    Dispose();
                    return;
                }
                observer.OnNext(value);
                published = element.IsAnimating(property) ? value : element.GetValue(property);
                active = true;
            }
            public void OnError(Exception error) => observer.OnError(error);
            public void OnCompleted() => observer.OnCompleted();
            public void Dispose() { ended = true; Source?.Dispose(); }
        }
    }

    public static class ResourceMembers
    {
        // A sidebar page is not attached to a top level while it is built; WPF still finds the
        // application's resources from there.
        internal static object? Lookup(StyledElement element, object key) =>
            ResourceNodeExtensions.TryFindResource(element, key, element.ActualThemeVariant, out var value) && value != AvaloniaProperty.UnsetValue
                ? value : Application(key);
        internal static object? Application(object key)
        {
            var app = Avalonia.Application.Current;
            return app != null && app.TryGetResource(key, app.ActualThemeVariant, out var value) ? value : null;
        }

        extension(Application app)
        {
            public object? TryFindResource(object key) => Application(key);
            public object FindResource(object key) => Application(key) ?? throw new ResourceReferenceKeyNotFoundException("Resource not found: " + key);
            public Window? MainWindow => InputTracker.MainTopLevel is Avalonia.Controls.Window { Content: Window window } ? window : null;
            public IReadOnlyList<Window> Windows => Window.Open;
            public void Shutdown(int exitCode = 0) =>
                (app.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Shutdown(exitCode);
        }
    }
}
