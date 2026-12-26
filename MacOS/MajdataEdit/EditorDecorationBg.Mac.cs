using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Animation;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using MajdataCore;
using SkiaSharp;

namespace MajdataEdit;

// Places the shared scene description on the render thread: the UI thread does no work per frame,
// so the animation cannot hold up typing.
internal static partial class EditorDecorationBg
{
    private static DecorationView FillHost(DecorationScene scene, string style) => new(scene) { Tag = style };

    // A composition visual is invisible to RenderTargetBitmap, so the views paint themselves here.
    internal static void RenderSnapshot(System.Windows.Media.Imaging.RenderTargetBitmap target, Visual content)
    {
        DecorationView.Snapshotting = true;
        try { target.Render(content); }
        finally { DecorationView.Snapshotting = false; }
    }

    private static string ThemeFile(string style, string file) => Path.Combine(AppContext.BaseDirectory, "Themes", style, file);

    private static void AddGradient(DecorationScene scene, GradientStops stops, double radius)
    {
        var colors = stops.Select(stop => new SKColor(stop.Color.ToUInt32())).ToArray();
        var offsets = stops.Select(stop => (float)stop.Offset).ToArray();
        scene.Children.Add(new DecorationNode
        {
            Width = W, Height = H,
            Paint = new SKPaint { Shader = SKShader.CreateRadialGradient(new((float)(W / 2), (float)(H / 2)), (float)radius, colors, offsets, SKShaderTileMode.Clamp) }
        });
    }

    private static DecorationNode AddImage(DecorationScene scene, string style, string name,
        double left, double top, double width, double opacity = 1.0, double rotateSeconds = 0)
    {
        var node = new DecorationNode { File = ThemeFile(style, name + ".png"), X = left, Y = top, Width = width, Opacity = _ => opacity };
        if (rotateSeconds != 0) Rotate(node, rotateSeconds, null);
        scene.Children.Add(node);
        return node;
    }

    private static void AddImageBottom(DecorationScene scene, string style, string name, double left, double width) =>
        AddImage(scene, style, name, left, 0, width).Sized = node => node.Y = H - node.Height;

    private static void AddCentered(DecorationScene scene, string style, string name, double width,
        double rotateSeconds = 0, bool pulse = false, bool tilt = false)
    {
        var node = AddImage(scene, style, name, (W - width) / 2, 0, width);
        node.Sized = sized => sized.Y = (H - sized.Height) / 2;
        var spline = new KeySpline(0.01, 0.99, 0.28, 0.99);
        if (pulse) node.Transform = time => Turn(-360 * spline.Progress(Phase(time, 100)));
        else if (tilt) node.Transform = time => Turn(90 * BackAndForth(time, 80));
        else if (rotateSeconds != 0) Rotate(node, rotateSeconds, null);
    }

    private static void AddRiser(DecorationScene scene, string style, string name, double left, double top, double width, double height,
        double periodSeconds, double delaySeconds, bool reverse = false, bool flip = false)
    {
        var node = AddImage(scene, style, name, left, top, width);
        var travel = height * 1.5 * (reverse ? -1 : 1);
        node.Origin = _ => default;
        node.Transform = time =>
        {
            var move = SKMatrix.CreateTranslation(0, (float)(travel * (1 - 2 * Phase(time - delaySeconds, periodSeconds))));
            return flip ? move.PreConcat(SKMatrix.CreateScale(1, -1, (float)(width / 2), (float)(height / 2))) : move;
        };
        node.Opacity = time => time < delaySeconds ? 0 : FadeEnds(Phase(time - delaySeconds, periodSeconds), .1);
    }

    private static void AddOrbiter(DecorationScene orbit, string style, string name, double left, double top, double width, double rotateSeconds) =>
        AddImage(orbit, style, name, left, top, width, rotateSeconds: rotateSeconds);

    private static void Rotate(DecorationNode node, double seconds, Point? center)
    {
        if (center is { } point) node.Origin = _ => new((float)point.X, (float)point.Y);
        node.Transform = time => Turn(Math.Sign(seconds) * 360 * Phase(time, Math.Abs(seconds)));
    }

    private static DecorationView BuildChunithm(string style)
    {
        var scene = new DecorationScene { Width = W, Height = H };
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        foreach (var layer in ChunithmBackground.Layers(style))
        {
            var node = new DecorationNode { X = layer.x, Y = layer.y, Width = layer.width, Height = layer.height, Opacity = _ => layer.opacity };
            scene.Children.Add(node);
            if (layer.solidColor != null)
            {
                node.Paint = new SKPaint { Color = new SKColor(FromHex(layer.solidColor).ToUInt32()) };
                continue;
            }
            node.File = ThemeFile(style, layer.file);
            node.GrayscaleScreen = layer.grayscaleScreen;
            node.Crop = true;
            if (layer.tileX != 0 || layer.tileY != 0)
            {
                node.Tile = new SKSize(layer.tileX != 0 ? layer.tileX : layer.width,
                    layer.tileY != 0 ? layer.tileY : layer.tileHeight != 0 ? layer.tileHeight : layer.height);
                var distance = -Math.Sign(layer.period) * (layer.tileX != 0 ? layer.tileX : layer.tileY);
                node.Scroll = time =>
                {
                    var offset = (float)(distance * Phase(time, Math.Abs(layer.period)));
                    return layer.tileX != 0 ? new SKPoint(offset, 0) : new SKPoint(0, offset);
                };
            }
            // Applied in this order, each around the middle of the layer.
            node.Transform = time =>
            {
                var matrix = SKMatrix.Identity;
                if (layer.shimmerPeriod > 0)
                    matrix = matrix.PostConcat(SKMatrix.CreateTranslation(0, (float)(5 * ease.Ease(BackAndForth(time, layer.shimmerPeriod / 2)))));
                if (layer.rotation != 0)
                    matrix = matrix.PostConcat(Turn(Math.Sign(layer.rotation) * 360 * Phase(time, Math.Abs(layer.rotation))));
                if (layer.pulse != 0)
                {
                    var scale = (float)(1 + layer.pulse * ease.Ease(BackAndForth(time, layer.period / 2)));
                    matrix = matrix.PostConcat(SKMatrix.CreateScale(scale, scale));
                }
                if (layer.driftY != 0)
                {
                    var part = (float)Phase(time, layer.period) - .5f;
                    matrix = matrix.PostConcat(SKMatrix.CreateTranslation(layer.driftX * part, layer.driftY * part));
                }
                return matrix;
            };
            if (layer.driftY != 0) node.Opacity = time => FadeEnds(Phase(time, layer.period), .04);
            else if (layer.shimmerPeriod > 0)
                node.Opacity = time => layer.opacity * (1 - ease.Ease(BackAndForth(time, layer.shimmerPeriod / 2)));
        }
        return FillHost(scene, style);
    }

    private static SKMatrix Turn(double degrees) => SKMatrix.CreateRotationDegrees((float)degrees);
    private static double Phase(double time, double period) => time <= 0 ? 0 : time % period / period;
    private static double BackAndForth(double time, double oneWay) => 1 - Math.Abs(1 - 2 * Phase(time, oneWay * 2));
    private static double FadeEnds(double phase, double part) => Math.Clamp(Math.Min(phase, 1 - phase) / part, 0, 1);
}

// One picture or filled rectangle. Built on the UI thread, completed by Load, then only read.
internal class DecorationNode
{
    private static readonly ConcurrentDictionary<(string, bool), SKImage?> decoded = new();
    private static readonly SKSamplingOptions smooth = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private SKImage? image;

    internal double X, Y;
    public double Width { get; init; }
    public double Height { get; set; }
    internal string? File;
    internal bool GrayscaleScreen, Crop;
    internal SKSize? Tile;
    internal SKPaint? Paint;
    internal Func<double, SKPoint>? Scroll;
    internal Func<double, double> Opacity = _ => 1;
    internal Func<double, SKMatrix>? Transform;
    internal Func<DecorationNode, SKPoint> Origin = node => new((float)(node.Width / 2), (float)(node.Height / 2));
    // Runs once the picture has told the height.
    internal Action<DecorationNode>? Sized;

    internal virtual void Load()
    {
        if (File == null) return;
        image = decoded.GetOrAdd((File, GrayscaleScreen), key => Decode(key.Item1, key.Item2));
        if (image == null) return;
        if (Height == 0) Height = Width * image.Height / image.Width;
        Sized?.Invoke(this);
    }

    internal void Draw(SKCanvas canvas, double time, Func<SKImage, SKImage> upload)
    {
        var opacity = Opacity(time);
        if (opacity <= 0) return;
        canvas.Save();
        canvas.Translate((float)X, (float)Y);
        if (Transform != null)
        {
            var origin = Origin(this);
            canvas.Translate(origin);
            canvas.Concat(Transform(time));
            canvas.Translate(-origin.X, -origin.Y);
        }
        DrawContent(canvas, time, (byte)Math.Round(opacity * 255), upload);
        canvas.Restore();
    }

    protected virtual void DrawContent(SKCanvas canvas, double time, byte alpha, Func<SKImage, SKImage> upload)
    {
        var area = SKRect.Create((float)Width, (float)Height);
        if (Paint != null) { canvas.DrawRect(area, Paint); return; }
        if (image == null) return;
        var picture = upload(image);
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha(alpha), IsAntialias = true };
        if (Tile is { } tile)
        {
            var scroll = Scroll!(time);
            var placement = SKMatrix.CreateScaleTranslation(tile.Width / image.Width, tile.Height / image.Height, scroll.X, scroll.Y);
            using var shader = SKShader.CreateImage(picture, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, smooth, placement);
            paint.Shader = shader;
            canvas.DrawRect(area, paint);
            return;
        }
        var source = SKRect.Create(image.Width, image.Height);
        canvas.DrawImage(picture, Crop ? source.AspectFit(area.Size) : source, area, smooth, paint);
    }

    // Null for a missing or damaged picture: the scene does without it.
    private static SKImage? Decode(string path, bool grayscaleScreen)
    {
        if (!System.IO.File.Exists(path)) return null;
        using var bitmap = SKBitmap.Decode(path);
        if (bitmap == null) return null;
        if (!grayscaleScreen) return SKImage.FromBitmap(bitmap);
        // For a grayscale source, screen blending equals white with alpha = luminance * alpha,
        // and a premultiplied channel already holds that product.
        using var screen = new SKBitmap(new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(screen)) { canvas.Clear(); canvas.DrawBitmap(bitmap, 0, 0); }
        var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(screen.GetPixelSpan());
        var white = new uint[pixels.Length];
        for (var index = 0; index < pixels.Length; index++) white[index] = (pixels[index] & 0xFF) * 0x01010101;
        return SKImage.FromPixelCopy(screen.Info, System.Runtime.InteropServices.MemoryMarshal.AsBytes(white.AsSpan()), screen.RowBytes);
    }
}

internal sealed class DecorationScene : DecorationNode
{
    public List<DecorationNode> Children { get; } = [];
    internal volatile bool Loaded;
    internal override void Load()
    {
        foreach (var child in Children) child.Load();
        Loaded = true;
    }
    protected override void DrawContent(SKCanvas canvas, double time, byte alpha, Func<SKImage, SKImage> upload)
    {
        foreach (var child in Children) child.Draw(canvas, time, upload);
    }

    // Covers the area from its top left corner, which is where WPF puts an overflowing Viewbox.
    internal void Fill(SKCanvas canvas, Size area, double time, Func<SKImage, SKImage> upload)
    {
        canvas.Save();
        canvas.ClipRect(SKRect.Create((float)area.Width, (float)area.Height));
        canvas.Scale((float)Math.Max(area.Width / Width, area.Height / Height));
        canvas.ClipRect(SKRect.Create((float)Width, (float)Height));
        Draw(canvas, time, upload);
        canvas.Restore();
    }
}

internal sealed class DecorationView : FrameworkElement
{
    internal static bool Snapshotting;
    private readonly DecorationScene scene;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private Task? loading;
    private CompositionCustomVisual? visual;

    internal DecorationView(DecorationScene scene)
    {
        this.scene = scene;
        this.IsVisibleChanged += (_, _) => Refresh();
    }

    // The editor's text area lies over the whole main background and most themes paint it opaque.
    private bool Shown => IsEffectivelyVisible && TopLevel.GetTopLevel(this) != null &&
        !(Parent is Border { Name: nameof(MainWindow.DecorationBgHost) } && Color.Parse(ThemeManager.CurrentTheme.editorBackground).A == byte.MaxValue);

    private async void Refresh()
    {
        if (!Shown) { visual?.SendHandlerMessage(double.NaN); return; }
        var late = loading is not { IsCompleted: true };
        await (loading ??= Task.Run(scene.Load));
        if (!Shown) return;
        if (visual == null)
        {
            visual = ElementComposition.GetElementVisual(this)!.Compositor.CreateCustomVisual(new Painter(scene));
            visual.Size = new Vector(Bounds.Width, Bounds.Height);
            ElementComposition.SetElementChildVisual(this, visual);
        }
        visual.SendHandlerMessage(clock.Elapsed.TotalSeconds);
        if (late) this.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeManager.ThemeChanged += Refresh;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeManager.ThemeChanged -= Refresh;
        if (visual == null) return;
        visual.SendHandlerMessage(Painter.Release);
        ElementComposition.SetElementChildVisual(this, null);
        visual = null;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (visual != null) visual.Size = new Vector(e.NewSize.Width, e.NewSize.Height);
    }

    public override void Render(DrawingContext context)
    {
        if (Snapshotting && scene.Loaded) context.Custom(new Still(scene, Bounds.Size, clock.Elapsed.TotalSeconds));
    }

    private sealed class Still(DecorationScene scene, Size size, double time) : ICustomDrawOperation
    {
        public Rect Bounds => new(size);
        public bool HitTest(Point point) => false;
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() { }
        public void Render(ImmediateDrawingContext context)
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()!.Lease();
            scene.Fill(lease.SkCanvas, size, time, image => image);
        }
    }

    // Lives on the render thread.
    private sealed class Painter(DecorationScene scene) : CompositionCustomVisualHandler
    {
        internal static readonly object Release = new();
        private readonly Dictionary<SKImage, SKImage> textures = [];
        private double offset = double.NaN;

        public override void OnMessage(object message)
        {
            if (ReferenceEquals(message, Release))
            {
                offset = double.NaN;
                foreach (var (image, texture) in textures) if (texture != image) texture.Dispose();
                textures.Clear();
                return;
            }
            var wasRunning = !double.IsNaN(offset);
            offset = (double)message - CompositionNow.TotalSeconds;
            if (double.IsNaN(offset)) return;
            Invalidate();
            if (!wasRunning) RegisterForNextAnimationFrameUpdate();
        }

        public override void OnAnimationFrameUpdate()
        {
            if (double.IsNaN(offset)) return;
            Invalidate();
            RegisterForNextAnimationFrameUpdate();
        }

        public override void OnRender(ImmediateDrawingContext context)
        {
            if (double.IsNaN(offset)) return;
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()!.Lease();
            var gpu = lease.GrContext;
            var canvas = lease.SkCanvas;
            var layered = lease.CurrentOpacity < 1;
            if (layered)
            {
                using var fade = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(lease.CurrentOpacity * 255)) };
                canvas.SaveLayer(fade);
            }
            // Skia's own texture cache is smaller than one scene and would upload it again every frame.
            scene.Fill(canvas, new Size(EffectiveSize.X, EffectiveSize.Y), offset + CompositionNow.TotalSeconds,
                image => gpu == null ? image : textures.TryGetValue(image, out var known) ? known : textures[image] = image.ToTextureImage(gpu, true) ?? image);
            if (layered) canvas.Restore();
        }
    }
}
