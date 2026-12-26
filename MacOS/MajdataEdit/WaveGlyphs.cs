using SkiaSharp;

namespace System.Drawing;

// Turn is an angle in steps of 1/128 radian.
internal readonly record struct WaveGlyph(char Shape, int Color, float Radius, int Turn = 0)
{
    internal static int Turns(float angle) => (int)MathF.Round(angle * 128f);
    internal float Angle => Turn / 128f;
}

public sealed partial class Graphics
{
    private static readonly Dictionary<(WaveGlyph Glyph, float Scale), SKImage> glyphs = [];

    // Notes are copied from small pictures made at the display's own resolution. Hundreds of
    // antialiased outlines per frame would take the GPU longer than a 120 Hz refresh lasts.
    // Like the bars, they move by whole physical pixels, which keeps them sharp.
    internal void DrawGlyph(WaveGlyph glyph, float x, float y, Action<Graphics, WaveGlyph> paint)
    {
        var matrix = canvas.TotalMatrix;
        var scale = matrix.ScaleX;
        const float outline = 3f;
        var center = (int)MathF.Ceiling((glyph.Radius + outline) * scale);
        if (!glyphs.TryGetValue((glyph, scale), out var image))
        {
            // Resizing the pane changes the angle of every slide.
            const int limit = 4096;
            if (glyphs.Count == limit)
            {
                foreach (var old in glyphs.Values) old.Dispose();
                glyphs.Clear();
            }
            using var surface = SKSurface.Create(Image.Info(center * 2 + 1, center * 2 + 1));
            using (var graphics = FromCanvas(surface.Canvas))
            {
                graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
                graphics.TranslateTransform(center, center);
                graphics.ScaleTransform(scale, scale);
                paint(graphics, glyph);
            }
            glyphs[(glyph, scale)] = image = surface.Snapshot();
        }
        var at = matrix.MapPoint(x, y);
        canvas.DrawImage(image, SKRect.Create((MathF.Floor(at.X + .5f) - center - matrix.TransX) / scale,
            (MathF.Floor(at.Y + .5f) - center - matrix.TransY) / scale, image.Width / scale, image.Height / scale),
            new SKSamplingOptions(SKFilterMode.Nearest));
    }
}
