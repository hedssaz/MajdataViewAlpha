using System;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using SkiaSharp;

namespace System.Drawing.Drawing2D
{
    public enum SmoothingMode { Default, HighQuality = 2, None, AntiAlias }
    public enum PixelOffsetMode { Default }
    public enum CombineMode { Intersect = 1 }
    public enum CompositingMode { SourceOver }
    public enum CompositingQuality { Default, HighQuality = 2 }
    public enum InterpolationMode { Default, HighQualityBicubic = 7 }

    public sealed class GraphicsState
    {
        internal SKMatrix Transform;
        internal SKPath? Clip;
        internal SKRect? Intersection;
        internal SmoothingMode Smoothing;
        internal PixelOffsetMode Offset;
        internal TextRenderingHint Text;
        internal CompositingMode Compositing;
        internal CompositingQuality Quality;
        internal InterpolationMode Interpolation;

        internal GraphicsState() { }
        internal GraphicsState Copy()
        {
            var copy = (GraphicsState)MemberwiseClone();
            if (Clip != null) copy.Clip = new SKPath(Clip);
            return copy;
        }
    }
}

namespace System.Drawing
{
    public sealed partial class Graphics : IDisposable
    {
        private readonly SKCanvas canvas;
        private readonly Stack<GraphicsState> saved = new();
        private GraphicsState state = new();

        private readonly bool ownsCanvas;

        private Graphics(SKCanvas canvas, bool ownsCanvas)
        {
            this.canvas = canvas;
            this.ownsCanvas = ownsCanvas;
            canvas.Save();
        }

        public static Graphics FromImage(Image image) => new(new SKCanvas(image.BitmapData), true);
        // Draws into a caller's canvas, such as a picture recorder. Its matrix must be identity.
        internal static Graphics FromCanvas(SKCanvas canvas) => new(canvas, false);
        public void Clear(Color color) => canvas.Clear((SKColor)(uint)color.ToArgb());
        public void Flush() => canvas.Flush();
        public void Dispose()
        {
            state.Clip?.Dispose();
            foreach (var item in saved) item.Clip?.Dispose();
            canvas.Restore();
            if (ownsCanvas) canvas.Dispose();
        }

        public SmoothingMode SmoothingMode { get => state.Smoothing; set => state.Smoothing = value; }
        public PixelOffsetMode PixelOffsetMode { get => state.Offset; set => state.Offset = value; }
        public TextRenderingHint TextRenderingHint { get => state.Text; set => state.Text = value; }
        public CompositingMode CompositingMode { get => state.Compositing; set => state.Compositing = value; }
        public CompositingQuality CompositingQuality { get => state.Quality; set => state.Quality = value; }
        public InterpolationMode InterpolationMode { get => state.Interpolation; set => state.Interpolation = value; }

        public void ScaleTransform(float sx, float sy) => canvas.Scale(sx, sy);
        public void TranslateTransform(float dx, float dy) => canvas.Translate(dx, dy);

        public GraphicsState Save()
        {
            state.Transform = canvas.TotalMatrix;
            saved.Push(state);
            state = state.Copy();
            return saved.Peek();
        }

        public void Restore(GraphicsState target)
        {
            do
            {
                state.Clip?.Dispose();
                state = saved.Pop();
            } while (state != target);
            ApplyClip(state.Transform);
        }

        // Skia clips only shrink. Rebuild from the unclipped canvas in device coordinates.
        private void ApplyClip(SKMatrix transform)
        {
            canvas.Restore();
            canvas.Save();
            if (state.Clip != null) canvas.ClipPath(state.Clip);
            if (state.Intersection is SKRect rect) canvas.ClipRect(rect);
            canvas.SetMatrix(transform);
        }

        public void SetClip(GraphicsPath path)
        {
            state.Clip?.Dispose();
            state.Clip = new SKPath(path.Path);
            state.Clip.Transform(canvas.TotalMatrix);
            state.Intersection = null;
            ApplyClip(canvas.TotalMatrix);
        }

        public void SetClip(RectangleF rectangle, CombineMode combineMode)
        {
            var device = canvas.TotalMatrix.MapRect(Rect(rectangle));
            state.Intersection = state.Intersection is SKRect old ? SKRect.Intersect(old, device) : device;
            ApplyClip(canvas.TotalMatrix);
        }

        private bool Smooth => SmoothingMode is SmoothingMode.HighQuality or SmoothingMode.AntiAlias;
        private static SKRect Rect(RectangleF r) => SKRect.Create(r.X, r.Y, r.Width, r.Height);

        private SKPaint Stroke(Pen pen)
        {
            var paint = pen.Paint;
            paint.IsAntialias = Smooth;
            paint.StrokeCap = pen.StartCap == LineCap.Round && pen.EndCap == LineCap.Round
                ? SKStrokeCap.Round : SKStrokeCap.Butt;
            return paint;
        }

        private SKPaint Fill(Brush brush)
        {
            brush.Paint.IsAntialias = Smooth;
            return brush.Paint;
        }

        // Integer stroke centers sit half a physical pixel inside Skia's grid.
        private float XOffset => .5f / canvas.TotalMatrix.ScaleX;
        private float YOffset => .5f / canvas.TotalMatrix.ScaleY;

        public void DrawLine(Pen pen, PointF start, PointF end) => DrawLine(pen, start.X, start.Y, end.X, end.Y);
        public void DrawLine(Pen pen, float x1, float y1, float x2, float y2)
        {
            var matrix = canvas.TotalMatrix;
            float dx = !Smooth && y1 == y2 ? 0 : .5f / matrix.ScaleX;
            float dy = !Smooth && x1 == x2 ? 0 : .5f / matrix.ScaleY;
            canvas.DrawLine(x1 + dx, y1 + dy, x2 + dx, y2 + dy, Stroke(pen));
        }

        public void DrawLines(Pen pen, PointF[] points)
        {
            using var path = new GraphicsPath();
            path.AddPoints(points, false);
            DrawPath(pen, path);
        }

        public void DrawPolygon(Pen pen, PointF[] points)
        {
            using var path = new GraphicsPath();
            path.AddPolygon(points);
            DrawPath(pen, path);
        }

        public void FillPolygon(Brush brush, PointF[] points)
        {
            using var path = new GraphicsPath();
            path.AddPolygon(points);
            FillPath(brush, path);
        }

        public void DrawPath(Pen pen, GraphicsPath path) => PaintPath(path, Stroke(pen));
        public void FillPath(Brush brush, GraphicsPath path) => PaintPath(path, Fill(brush));

        private void PaintPath(GraphicsPath path, SKPaint paint)
        {
            canvas.Save();
            canvas.Translate(XOffset, YOffset);
            canvas.DrawPath(path.Path, paint);
            canvas.Restore();
        }

        public void DrawEllipse(Pen pen, float x, float y, float width, float height) =>
            canvas.DrawOval(SKRect.Create(x + XOffset, y + YOffset, width, height), Stroke(pen));
        public void FillEllipse(Brush brush, float x, float y, float width, float height) =>
            canvas.DrawOval(SKRect.Create(x + XOffset, y + YOffset, width, height), Fill(brush));
        public void DrawArc(Pen pen, float x, float y, float width, float height, float start, float sweep) =>
            canvas.DrawArc(SKRect.Create(x + XOffset, y + YOffset, width, height), start, sweep, false, Stroke(pen));

        public void FillRectangle(Brush brush, RectangleF rect) =>
            FillRectangle(brush, rect.X, rect.Y, rect.Width, rect.Height);
        public void FillRectangle(Brush brush, float x, float y, float width, float height)
        {
            if (Smooth) { x += XOffset; y += YOffset; }
            canvas.DrawRect(x, y, width, height, Fill(brush));
        }

        public void DrawImageUnscaled(Image image, int x, int y) => canvas.DrawBitmap(image.BitmapData, x, y);
        public void DrawImage(Image image, RectangleF dest) =>
            DrawImage(image, dest, new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel);

        public void DrawImage(Image image, RectangleF dest, float x, float y, float width, float height,
            GraphicsUnit unit, ImageAttributes? attributes = null) =>
            DrawImage(image, dest, new RectangleF(x, y, width, height), unit, attributes);

        public void DrawImage(Image image, RectangleF dest, RectangleF src, GraphicsUnit unit,
            ImageAttributes? attributes = null)
        {
            // Isolate atlas cells before filtering so neither cubic taps nor mip levels cross a seam.
            var bounds = new SKRectI((int)MathF.Floor(src.Left), (int)MathF.Floor(src.Top),
                (int)MathF.Ceiling(src.Right), (int)MathF.Ceiling(src.Bottom));
            using var pixels = image.BitmapData.PeekPixels();
            using var subset = pixels.ExtractSubset(bounds);
            using var source = SKImage.FromPixels(subset);
            using var paint = new SKPaint { ColorFilter = attributes?.Filter };
            var sampling = new SKSamplingOptions(SKFilterMode.Linear);
            if (InterpolationMode == InterpolationMode.HighQualityBicubic)
            {
                var size = canvas.TotalMatrix.MapRect(Rect(dest));
                sampling = size.Width < src.Width || size.Height < src.Height
                    ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
                    : new SKSamplingOptions(SKCubicResampler.Mitchell);
            }
            src.Offset(-bounds.Left, -bounds.Top);
            canvas.DrawImage(source, Rect(src), Rect(dest), sampling, paint);
        }
    }
}
