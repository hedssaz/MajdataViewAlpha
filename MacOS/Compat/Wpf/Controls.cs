using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Avalonia.Interactivity;

namespace System.Windows
{
    public class RoutedPropertyChangedEventArgs<T>(T oldValue, T newValue) : RoutedEventArgs
    {
        public T OldValue => oldValue;
        public T NewValue => newValue;
    }
}

namespace System.Windows.Controls
{
    public enum VirtualizationMode { Standard, Recycling }

    // Adds the members that derived WPF code calls without naming an instance; C# does not look
    // up extension members there.
    public class UserControl : Avalonia.Controls.UserControl
    {
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.UserControl);
        public Visibility Visibility { get => ElementMembers.get_Visibility(this); set => ElementMembers.set_Visibility(this, value); }
        public double ActualWidth => Bounds.Width;
        public double ActualHeight => Bounds.Height;
        public object? TryFindResource(object key) => ResourceMembers.Lookup(this, key);
        public object FindResource(object key) => ElementMembers.FindResource(this, key);
        public void SetResourceReference(DependencyProperty property, object key) => ElementMembers.SetResourceReference(this, property, key);
        public Point PointToScreen(Point point) => ElementMembers.PointToScreen(this, point);
        public Point PointFromScreen(Point point) => ElementMembers.PointFromScreen(this, point);
        public Point TranslatePoint(Point point, FrameworkElement relativeTo) => ElementMembers.TranslatePoint(this, point, relativeTo);
        public bool CaptureMouse() => Mouse.Capture(this);
        public void ReleaseMouseCapture() => ElementMembers.ReleaseMouseCapture(this);
        public bool IsMouseOver => IsPointerOver;
        public static DependencyProperty StyleProperty => ThemeProperty;
        public void BeginAnimation(DependencyProperty property, Media.Animation.AnimationTimeline? timeline) =>
            AnimationMembers.BeginAnimation(this, property, timeline);
    }

    public class ContextMenu : Avalonia.Controls.ContextMenu
    {
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.ContextMenu);
        public new bool IsOpen
        {
            get => base.IsOpen;
            set { if (value) Open(PlacementTarget as FrameworkElement); else Close(); }
        }
    }

    // Adds opening from code. Avalonia only shows a tip that belongs to a control.
    public class ToolTip : Avalonia.Controls.ToolTip
    {
        private bool open;
        private object? replaced;
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.ToolTip);
        public FrameworkElement? PlacementTarget { get; set; }
        public bool IsOpen
        {
            get => open;
            set
            {
                if (open == value) return;
                var target = PlacementTarget ?? throw new InvalidOperationException("ToolTip has no PlacementTarget.");
                open = value;
                if (value) { replaced = GetTip(target); SetTip(target, this); SetIsOpen(target, true); }
                else { SetIsOpen(target, false); SetTip(target, replaced); }
            }
        }
    }

    public class PasswordBox : TextBox
    {
        public PasswordBox()
        {
            PasswordChar = '●';
            TextChanged += (_, e) => PasswordChanged?.Invoke(this, e);
        }
        protected override Type StyleKeyOverride => typeof(TextBox);
        public string Password { get => Text ?? ""; set => Text = value; }
        public event RoutedEventHandler? PasswordChanged;
    }

    // Base for elements that paint themselves and handle the mouse through WPF's virtual methods.
    public abstract class DrawnElement : FrameworkElement
    {
        protected virtual void OnRender(DrawingContext context) { }
        public sealed override void Render(DrawingContext context) => OnRender(context);
        protected virtual void OnMouseLeftButtonDown(MouseButtonEventArgs e) { }
        protected virtual void OnMouseLeftButtonUp(MouseButtonEventArgs e) { }
        protected virtual void OnMouseMove(MouseEventArgs e) { }
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                OnMouseLeftButtonDown(new MouseButtonEventArgs(e, MouseButton.Left, e.ClickCount));
        }
        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (e.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonReleased)
                OnMouseLeftButtonUp(new MouseButtonEventArgs(e, MouseButton.Left, 1));
        }
        protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); OnMouseMove(new MouseEventArgs(e)); }
        public double ActualWidth => Bounds.Width;
        public double ActualHeight => Bounds.Height;
        protected bool IsMouseCaptured => InputTracker.IsCapturedBy(this);
        public bool CaptureMouse() => Mouse.Capture(this);
        public void ReleaseMouseCapture() => ElementMembers.ReleaseMouseCapture(this);
        public object? TryFindResource(object key) => ResourceMembers.Lookup(this, key);
        public object FindResource(object key) => ElementMembers.FindResource(this, key);
    }
}

namespace System.Windows.Controls.Primitives
{
    public class UniformGrid : Avalonia.Controls.Primitives.UniformGrid;
    public class ScrollBar : Avalonia.Controls.Primitives.ScrollBar
    {
        protected override Type StyleKeyOverride => typeof(Avalonia.Controls.Primitives.ScrollBar);
    }
    public static class Selector { public static readonly RoutedEvent SelectionChangedEvent = SelectingItemsControl.SelectionChangedEvent; }
    public static class ButtonBase { public static readonly RoutedEvent ClickEvent = Button.ClickEvent; }

    public static class LayoutInformation
    {
        public static Rect GetLayoutSlot(FrameworkElement element) => element.Bounds.Inflate(element.Margin);
    }
}

namespace System.Windows.Shapes
{
    public class Shape { public static readonly DependencyProperty StrokeProperty = Avalonia.Controls.Shapes.Shape.StrokeProperty; }
    public class Rectangle : Avalonia.Controls.Shapes.Rectangle;
    public class Ellipse : Avalonia.Controls.Shapes.Ellipse;
    public class Path : Avalonia.Controls.Shapes.Path;
    public class Polygon : Avalonia.Controls.Shapes.Polygon;
    public class Polyline : Avalonia.Controls.Shapes.Polyline;
    public class Line : Avalonia.Controls.Shapes.Line
    {
        public double X1 { get => StartPoint.X; set => StartPoint = StartPoint.WithX(value); }
        public double Y1 { get => StartPoint.Y; set => StartPoint = StartPoint.WithY(value); }
        public double X2 { get => EndPoint.X; set => EndPoint = EndPoint.WithX(value); }
        public double Y2 { get => EndPoint.Y; set => EndPoint = EndPoint.WithY(value); }
    }
}

namespace System.Windows.Media
{
    public sealed class PointCollection : List<Point>;
    public sealed class GradientStopCollection : GradientStops;
}

namespace System.Windows
{
    public static class DataFormats { public const string FileDrop = "FileDrop"; }
    public sealed class DroppedData(IDataTransfer transfer)
    {
        public bool GetDataPresent(string format) => format == DataFormats.FileDrop && transfer.Contains(DataFormat.File);
        public object? GetData(string format) => format != DataFormats.FileDrop ? null :
            transfer.TryGetFiles()?.Select(item => Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(item)).OfType<string>().ToArray();
    }
}

namespace System.Windows.Data { public static class DataNamespace; }
namespace System.Windows.Markup { public static class MarkupNamespace; }
namespace System.Windows.Media.Media3D { public static class Media3DNamespace; }

namespace MajdataMac.Compat
{
    public static class ControlMembers
    {
        private static readonly AttachedProperty<LineStackingStrategy> stacking =
            AvaloniaProperty.RegisterAttached<FrameworkElement, LineStackingStrategy>("LineStackingStrategy", typeof(ControlMembers));

        extension(DragEventArgs e)
        {
            public DroppedData Data => new(e.DataTransfer);
            public DragDropEffects Effects { get => e.DragEffects; set => e.DragEffects = value; }
        }
        extension(TextBlock text)
        {
            // Avalonia's LineHeight is always exact, which is what BlockLineHeight asks for.
            public LineStackingStrategy LineStackingStrategy { get => text.GetValue(stacking); set => text.SetValue(stacking, value); }
            public static DependencyProperty LineStackingStrategyProperty => stacking;
        }
        extension(TemplatedControl control)
        {
            public ScrollBarVisibility VerticalScrollBarVisibility
            {
                get => ScrollViewer.GetVerticalScrollBarVisibility(control);
                set => ScrollViewer.SetVerticalScrollBarVisibility(control, value);
            }
            public ScrollBarVisibility HorizontalScrollBarVisibility
            {
                get => ScrollViewer.GetHorizontalScrollBarVisibility(control);
                set => ScrollViewer.SetHorizontalScrollBarVisibility(control, value);
            }
            public static DependencyProperty FocusVisualStyleProperty => FrameworkElement.FocusAdornerProperty;
        }
        extension(FrameworkElement)
        {
            public static DependencyProperty StyleProperty => StyledElement.ThemeProperty;
        }
        extension(VirtualizingPanel)
        {
            // Hints only: Avalonia's lists always recycle their rows, and its tree never does.
            public static void SetIsVirtualizing(FrameworkElement owner, bool value) { }
            public static void SetVirtualizationMode(FrameworkElement owner, VirtualizationMode mode) { }
        }
        extension(Slider slider)
        {
            // Avalonia's slider always jumps to the clicked point.
            public bool IsMoveToPointEnabled { get => true; set { } }
        }
        extension(ItemsControl)
        {
            public static DependencyObject? ContainerFromElement(ItemsControl owner, DependencyObject? element)
            {
                for (var current = element as Visual; current != null && current != owner; current = Avalonia.VisualTree.VisualExtensions.GetVisualParent(current))
                    if (current is FrameworkElement control && owner.IndexFromContainer(control) >= 0) return control;
                return null;
            }
        }
        extension(ScrollChangedEventArgs e)
        {
            public double HorizontalChange => e.OffsetDelta.X;
            public double VerticalChange => e.OffsetDelta.Y;
            public double ViewportWidthChange => e.ViewportDelta.X;
            public double ViewportHeightChange => e.ViewportDelta.Y;
            public double ExtentWidthChange => e.ExtentDelta.X;
            public double ExtentHeightChange => e.ExtentDelta.Y;
        }
        extension(ScrollViewer viewer)
        {
            public void ScrollToTop() => viewer.ScrollToVerticalOffset(0);
            public void ScrollToBottom() => viewer.ScrollToVerticalOffset(double.MaxValue);
        }
    }

    public static class ShapeMembers
    {
        extension(Avalonia.Controls.Shapes.Shape shape)
        {
            public PenLineCap StrokeStartLineCap { get => shape.StrokeLineCap; set => shape.StrokeLineCap = value; }
            public PenLineCap StrokeEndLineCap { get => shape.StrokeLineCap; set => shape.StrokeLineCap = value; }
            public PenLineJoin StrokeLineJoin { get => shape.StrokeJoin; set => shape.StrokeJoin = value; }
        }
    }
}
