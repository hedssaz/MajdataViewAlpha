using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace MajdataMac;

// The source of the waveform image. Each time the image is drawn, paint records the waveform in
// physical pixels and the window's own GPU canvas plays the recording back; no bitmap is involved.
public sealed class WaveSurface(Func<PixelSize> measure, Action<SKCanvas> paint) : IImage
{
    private PixelSize size = new(1, 1);
    // Only the proportions matter: the image is stretched to its control.
    public Size Size => size.ToSize(1);

    public void Draw(DrawingContext context, Rect source, Rect destination)
    {
        size = measure();
        using var recorder = new SKPictureRecorder();
        paint(recorder.BeginRecording(SKRect.Create(size.Width, size.Height)));
        context.Custom(new Playback(destination, size, recorder.EndRecording()));
    }

    private sealed class Playback(Rect bounds, PixelSize size, SKPicture picture) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point point) => bounds.Contains(point);
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() => picture.Dispose();

        public void Render(ImmediateDrawingContext context)
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()!.Lease();
            var canvas = lease.SkCanvas;
            canvas.Save();
            canvas.Translate((float)bounds.X, (float)bounds.Y);
            canvas.Scale((float)(bounds.Width / size.Width), (float)(bounds.Height / size.Height));
            // The recording clears its canvas, which would otherwise reach the whole window.
            canvas.ClipRect(SKRect.Create(size.Width, size.Height));
            canvas.DrawPicture(picture);
            canvas.Restore();
        }
    }
}
