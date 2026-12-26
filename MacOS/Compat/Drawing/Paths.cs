using System;
using System.Drawing.Drawing2D;
using SkiaSharp;
using DashStyle = System.Drawing.Drawing2D.DashStyle;

namespace System.Drawing
{
    public abstract class Brush : IDisposable
    {
        internal SKPaint Paint { get; }
        internal Brush(Color color) => Paint = new SKPaint { Color = (SKColor)(uint)color.ToArgb() };
        public void Dispose() => Paint.Dispose();
    }

    public sealed class SolidBrush(Color color) : Brush(color);

    public sealed class Pen(Color color, float width = 1) : IDisposable
    {
        internal SKPaint Paint { get; } = new()
        {
            Color = (SKColor)(uint)color.ToArgb(), Style = SKPaintStyle.Stroke,
            StrokeWidth = width, StrokeMiter = 10
        };

        public LineJoin LineJoin
        {
            get;
            set
            {
                field = value;
                Paint.StrokeJoin = value == LineJoin.Round ? SKStrokeJoin.Round : SKStrokeJoin.Miter;
            }
        }

        public LineCap StartCap { get; set; }
        public LineCap EndCap { get; set; }

        public DashStyle DashStyle
        {
            get;
            set
            {
                field = value;
                using var effect = value == DashStyle.Solid ? null :
                    SKPathEffect.CreateDash([value == DashStyle.Dash ? width * 3 : width, width], 0);
                Paint.PathEffect = effect;
            }
        }

        public void Dispose() => Paint.Dispose();
    }
}

namespace System.Drawing.Drawing2D
{
    // MainWindowCore imports this type by alias.
    public sealed class LinearGradientBrush : Brush
    {
        internal LinearGradientBrush(SKShader gradient) : base(Color.White) => Paint.Shader = gradient;
    }

    public enum FillMode { Alternate }
    public enum LineJoin { Miter, Round = 2 }
    public enum LineCap { Flat, Round = 2 }
    public enum DashStyle { Solid, Dash, Dot }

    public sealed class Matrix : IDisposable
    {
        internal SKMatrix Value = SKMatrix.Identity;
        public void Translate(float dx, float dy) => Value = Value.PreConcat(SKMatrix.CreateTranslation(dx, dy));
        public void Dispose() { }
    }

    public sealed class GraphicsPath : IDisposable
    {
        internal SKPath Path { get; } = new() { FillType = SKPathFillType.EvenOdd };
        public GraphicsPath(FillMode fillMode = FillMode.Alternate) { }

        public void AddLine(PointF start, PointF end)
        {
            var first = new SKPoint(start.X, start.Y);
            if (Path.IsEmpty) Path.MoveTo(first);
            else if (Path.LastPoint != first) Path.LineTo(first);
            Path.LineTo(end.X, end.Y);
        }

        internal void AddPoints(PointF[] points, bool close)
        {
            Path.MoveTo(points[0].X, points[0].Y);
            for (int i = 1; i < points.Length; i++)
                Path.LineTo(points[i].X, points[i].Y);
            if (close) Path.Close();
        }

        public void AddPolygon(PointF[] points) => AddPoints(points, true);

        public void AddString(string text, FontFamily family, int style, float emSize, PointF origin, StringFormat format)
        {
            using var font = new Font(family, emSize, (FontStyle)style, GraphicsUnit.Pixel);
            foreach (var run in font.Layout(text, new RectangleF(origin, SizeF.Empty), format))
            {
                using var outline = run.Font.GetTextPath(run.Text, new SKPoint(run.X, run.Baseline));
                Path.AddPath(outline);
            }
        }

        public void Transform(Matrix matrix) => Path.Transform(matrix.Value);
        public RectangleF GetBounds()
        {
            var bounds = Path.TightBounds;
            return new RectangleF(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        }

        public void Dispose() => Path.Dispose();
    }
}
