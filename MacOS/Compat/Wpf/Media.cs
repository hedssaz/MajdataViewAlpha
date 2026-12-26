using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Avalonia.VisualTree;
using NativeFontFamily = Avalonia.Media.FontFamily;
using NativeTypeface = Avalonia.Media.Typeface;

namespace System.Windows
{
    public static class FontWeights
    {
        public static FontWeight Light => FontWeight.Light;
        public static FontWeight Normal => FontWeight.Normal;
        public static FontWeight Regular => FontWeight.Normal;
        public static FontWeight Medium => FontWeight.Medium;
        public static FontWeight SemiBold => FontWeight.SemiBold;
        public static FontWeight Bold => FontWeight.Bold;
        public static FontWeight Black => FontWeight.Black;
    }
    public static class FontStyles
    {
        public static FontStyle Normal => FontStyle.Normal;
        public static FontStyle Italic => FontStyle.Italic;
    }
    public static class FontStretches
    {
        public static FontStretch Normal => FontStretch.Normal;
    }
    public readonly record struct DpiScale(double DpiScaleX, double DpiScaleY)
    {
        public double PixelsPerDip => DpiScaleY;
        public double PixelsPerInchX => DpiScaleX * 96;
        public double PixelsPerInchY => DpiScaleY * 96;
    }
}

namespace System.Windows.Media
{
    public sealed class ColorConverter
    {
        public static object ConvertFromString(string text) => Color.Parse(text);
    }
    public sealed class BrushConverter
    {
        public object? ConvertFromString(string text) => new SolidColorBrush(Color.Parse(text));
    }

    // Avalonia's Brushes are typed as interfaces, which do not fit variables declared as Brush.
    public static class Brushes
    {
        private static readonly Dictionary<Color, SolidColorBrush> made = [];
        private static SolidColorBrush Get(Color color) => made.TryGetValue(color, out var brush) ? brush : made[color] = new SolidColorBrush(color);
        public static SolidColorBrush Transparent => Get(Colors.Transparent);
        public static SolidColorBrush White => Get(Colors.White);
        public static SolidColorBrush Black => Get(Colors.Black);
        public static SolidColorBrush Gray => Get(Colors.Gray);
        public static SolidColorBrush LightGray => Get(Colors.LightGray);
        public static SolidColorBrush DimGray => Get(Colors.DimGray);
        public static SolidColorBrush Red => Get(Colors.Red);
        public static SolidColorBrush Coral => Get(Colors.Coral);
        public static SolidColorBrush CornflowerBlue => Get(Colors.CornflowerBlue);
        public static SolidColorBrush DodgerBlue => Get(Colors.DodgerBlue);
        public static SolidColorBrush Goldenrod => Get(Colors.Goldenrod);
        public static SolidColorBrush IndianRed => Get(Colors.IndianRed);
        public static SolidColorBrush MediumPurple => Get(Colors.MediumPurple);
        public static SolidColorBrush MediumSeaGreen => Get(Colors.MediumSeaGreen);
    }

    public static class DashStyles
    {
        public static IDashStyle? Solid => null;
        public static IDashStyle Dash => DashStyle.Dash;
        public static IDashStyle Dot => DashStyle.Dot;
    }

    // For code that has to spell out the WPF type beside System.Drawing's FontFamily.
    public sealed class FontFamily(string source)
    {
        public string Source => source;
        private NativeFontFamily? native;
        private FontFamily(NativeFontFamily family) : this(family.ToString()) => native = family;
        public static implicit operator NativeFontFamily(FontFamily family) => family.native ??= new NativeFontFamily(family.Source);
        public static implicit operator FontFamily(NativeFontFamily family) => new(family);
    }

    public class FormattedText(string text, CultureInfo culture, FlowDirection direction, NativeTypeface typeface, double size, IBrush? foreground)
        : Avalonia.Media.FormattedText(text, culture, direction, typeface, size, foreground)
    {
        // Avalonia lays text out in device-independent units at any scale.
        public FormattedText(string text, CultureInfo culture, FlowDirection direction, NativeTypeface typeface, double size, IBrush? foreground,
            double pixelsPerDip) : this(text, culture, direction, typeface, size, foreground) { }
    }

    public static class Fonts
    {
        // baseUri is a folder and location "./file", the form FontLibrary uses.
        public static ICollection<NativeFontFamily> GetFontFamilies(Uri baseUri, string location) =>
            FontFileCollection.Add(IO.Path.GetFullPath(IO.Path.Combine(baseUri.LocalPath, location)));
    }

    public static class VisualTreeHelper
    {
        public static DependencyObject? GetParent(DependencyObject element) => (element as Visual)?.GetVisualParent();
        public static int GetChildrenCount(DependencyObject element) => (element as Visual)?.GetVisualChildren().Count() ?? 0;
        public static DependencyObject GetChild(DependencyObject element, int index) => ((Visual)element).GetVisualChildren().ElementAt(index);
        public static DpiScale GetDpi(Visual element)
        {
            var scale = (TopLevel.GetTopLevel(element) ?? InputTracker.MainTopLevel)?.RenderScaling ?? 1;
            return new DpiScale(scale, scale);
        }
    }

    public enum BitmapScalingMode { Unspecified, LowQuality, HighQuality, Linear = LowQuality, Fant = HighQuality, NearestNeighbor }
    public enum ClearTypeHint { Auto, Enabled }
    public enum TextFormattingMode { Ideal, Display }
}

namespace System.Windows.Interop
{
    public enum RenderMode { Default, SoftwareOnly }
    public sealed class WindowInteropHelper(Window window)
    {
        public IntPtr Handle => window.Native?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
    }
}

namespace MajdataMac.Compat
{
    using System.Windows.Interop;

    public static class MediaMembers
    {
        extension(RenderOptions)
        {
            // The renderer is chosen before the first window exists, so this only carries the setting.
            public static RenderMode ProcessRenderMode { get => renderMode; set => renderMode = value; }
            public static void SetBitmapScalingMode(DependencyObject target, BitmapScalingMode mode)
            {
                if (target is Visual visual) RenderOptions.SetBitmapInterpolationMode(visual, mode switch
                {
                    BitmapScalingMode.HighQuality => BitmapInterpolationMode.HighQuality,
                    BitmapScalingMode.NearestNeighbor => BitmapInterpolationMode.None,
                    BitmapScalingMode.LowQuality => BitmapInterpolationMode.LowQuality,
                    _ => BitmapInterpolationMode.Unspecified
                });
            }
            public static void SetClearTypeHint(DependencyObject target, ClearTypeHint hint) { }
        }
        private static RenderMode renderMode;

        extension(TextOptions)
        {
            public static void SetTextFormattingMode(DependencyObject target, TextFormattingMode mode) { }
        }

        extension(Transform)
        {
            public static Transform Identity => new MatrixTransform(Matrix.Identity);
        }

        extension(TextRenderingMode)
        {
            // macOS has no subpixel text.
            public static TextRenderingMode ClearType => TextRenderingMode.Antialias;
        }
        extension(TextHintingMode)
        {
            public static TextHintingMode Fixed => TextHintingMode.None;
        }

        extension(Matrix matrix)
        {
            public double OffsetX => matrix.M31;
            public double OffsetY => matrix.M32;
        }

        extension(Brush brush)
        {
            public Brush Clone() => brush is SolidColorBrush solid ? new SolidColorBrush(solid.Color, solid.Opacity)
                : throw new NotSupportedException("Only solid brushes are copied.");
            public Brush CloneCurrentValue() => brush.Clone();
        }

        extension(Drawing drawing)
        {
            public Rect Bounds => drawing.GetBounds();
        }

        extension(DrawingContext context)
        {
            public void DrawRoundedRectangle(IBrush? brush, IPen? pen, Rect bounds, double radiusX, double radiusY) =>
                context.DrawRectangle(brush, pen, bounds, radiusX, radiusY);
            public DrawingContext.PushedState PushTransform(Transform transform) => context.PushTransform(transform.Value);
            public void DrawDrawing(Drawing drawing)
            {
                var bounds = drawing.GetBounds();
                context.DrawImage(new DrawingImage(drawing), new Rect(bounds.Size), bounds);
            }
        }

        extension(StreamGeometryContext context)
        {
            // WPF closes the figure from here; Avalonia needs EndFigure for that.
            public void BeginFigure(Point start, bool isFilled, bool isClosed)
            {
                if (isClosed) throw new NotSupportedException("Use EndFigure(true).");
                context.BeginFigure(start, isFilled);
            }
            public void LineTo(Point point, bool isStroked, bool isSmoothJoin) => context.LineTo(point, isStroked);
        }

        // Avalonia graphics objects have no frozen state.
        extension(DependencyObject value)
        {
            public void Freeze() { }
            public bool IsFrozen => false;
        }

        extension(Point point)
        {
            public double Length => Math.Sqrt(point.X * point.X + point.Y * point.Y);
        }
    }
}
