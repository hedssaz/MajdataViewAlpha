using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using Avalonia.Platform;

namespace System.Windows
{
    public readonly record struct Int32Rect(int X, int Y, int Width, int Height)
    {
        public static implicit operator PixelRect(Int32Rect value) => new(value.X, value.Y, value.Width, value.Height);
    }
}

namespace System.Windows.Media
{
    public readonly record struct WpfPixelFormat(PixelFormat Layout, AlphaFormat Alpha, int BitsPerPixel);
    public static class PixelFormats
    {
        public static WpfPixelFormat Bgra32 => new(Avalonia.Platform.PixelFormats.Bgra8888, AlphaFormat.Unpremul, 32);
        public static WpfPixelFormat Pbgra32 => new(Avalonia.Platform.PixelFormats.Bgra8888, AlphaFormat.Premul, 32);
    }
}

namespace System.Windows.Media.Imaging
{
    public enum BitmapCacheOption { Default, OnLoad }
    [Flags] public enum BitmapCreateOptions { None = 0, IgnoreImageCache = 8 }

    // Avalonia's Bitmap is decoded by its constructor, so the WPF object with a separate EndInit
    // wraps one and converts to it.
    public sealed class BitmapImage : IImage, IDisposable
    {
        private Bitmap? bitmap;
        public BitmapImage() { }
        public BitmapImage(Uri source) { UriSource = source; EndInit(); }
        public Uri? UriSource { get; set; }
        public Stream? StreamSource { get; set; }
        public int DecodePixelWidth { get; set; }
        public int DecodePixelHeight { get; set; }
        public BitmapCacheOption CacheOption { get; set; }
        public BitmapCreateOptions CreateOptions { get; set; }
        public bool IsFrozen => true;
        public void Freeze() { }
        public void BeginInit() { }
        public void EndInit()
        {
            using var opened = StreamSource == null ? Open(UriSource ?? throw new InvalidOperationException("BitmapImage has no source.")) : null;
            var stream = StreamSource ?? opened!;
            try
            {
                bitmap = DecodePixelWidth > 0 ? Bitmap.DecodeToWidth(stream, DecodePixelWidth)
                    : DecodePixelHeight > 0 ? Bitmap.DecodeToHeight(stream, DecodePixelHeight) : new Bitmap(stream);
            }
            // Callers catch the exception WPF raises for an unreadable picture.
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NullReferenceException)
            { throw new NotSupportedException("The image cannot be decoded.", error); }
        }
        private static Stream Open(Uri uri)
        {
            const string component = ";component/";
            if (uri.IsAbsoluteUri && uri.IsFile) return File.OpenRead(uri.LocalPath);
            var text = uri.OriginalString;
            var at = text.IndexOf(component, StringComparison.Ordinal);
            return text.StartsWith("pack://", StringComparison.Ordinal) && at > 0
                ? AssetLoader.Open(new Uri($"avares://{text[(text.LastIndexOf('/', at) + 1)..at]}/{text[(at + component.Length)..]}"))
                : uri.IsAbsoluteUri ? AssetLoader.Open(uri) : File.OpenRead(text);
        }

        public Bitmap Bitmap => bitmap ?? throw new InvalidOperationException("BitmapImage was not initialised.");
        public int PixelWidth => Bitmap.PixelSize.Width;
        public int PixelHeight => Bitmap.PixelSize.Height;
        public double Width => Size.Width;
        public double Height => Size.Height;
        public Size Size => Bitmap.Size;
        public void Draw(DrawingContext context, Rect source, Rect destination) => ((IImage)Bitmap).Draw(context, source, destination);
        public void Dispose() => bitmap?.Dispose();
        public static implicit operator Bitmap(BitmapImage image) => image.Bitmap;
    }

    // The format is always premultiplied BGRA, the only one WPF accepts here as well.
#pragma warning disable CS9113
    public class RenderTargetBitmap(int pixelWidth, int pixelHeight, double dpiX, double dpiY, WpfPixelFormat format)
        : Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(pixelWidth, pixelHeight), new Vector(dpiX, dpiY));
#pragma warning restore CS9113

    public sealed class FormatConvertedBitmap : WriteableBitmap
    {
        public FormatConvertedBitmap(Bitmap source, WpfPixelFormat format, object? palette, double alphaThreshold)
            : base(source.PixelSize, source.Dpi, format.Layout, format.Alpha)
        {
            using var target = Lock();
            // Copying into a locked framebuffer converts to its layout and alpha mode.
            source.CopyPixels(target);
        }
    }

    public sealed class CroppedBitmap : WriteableBitmap
    {
        public CroppedBitmap(Bitmap source, Int32Rect area)
            : base(new PixelSize(area.Width, area.Height), source.Dpi, Avalonia.Platform.PixelFormats.Bgra8888, global::Avalonia.Platform.AlphaFormat.Premul)
        {
            if (source.Format == Avalonia.Platform.PixelFormats.Bgra8888 && source.AlphaFormat == global::Avalonia.Platform.AlphaFormat.Premul)
            {
                Copy(source, area, this);
                return;
            }
            // Copying a part keeps the layout of the source, so only that part is converted afterwards.
            using var part = new WriteableBitmap(PixelSize, source.Dpi, source.Format, source.AlphaFormat);
            Copy(source, area, part);
            using var converted = Lock();
            part.CopyPixels(converted);
        }

        private static void Copy(Bitmap source, Int32Rect area, WriteableBitmap target)
        {
            using var pixels = target.Lock();
            source.CopyPixels(area, pixels.Address, pixels.RowBytes * area.Height, pixels.RowBytes);
        }
    }

    public sealed class BitmapFrame
    {
        internal Bitmap Source { get; private init; } = null!;
        public static BitmapFrame Create(Bitmap source) => new() { Source = source };
    }

    public sealed class PngBitmapEncoder
    {
        public List<BitmapFrame> Frames { get; } = [];
        public void Save(Stream stream) => Frames[0].Source.Save(stream, new PngBitmapEncoderOptions());
    }
}

namespace MajdataMac.Compat
{
    public static class BitmapMembers
    {
        extension(Bitmap bitmap)
        {
            public int PixelWidth => bitmap.PixelSize.Width;
            public int PixelHeight => bitmap.PixelSize.Height;
            public double Width => bitmap.Size.Width;
            public double Height => bitmap.Size.Height;
            public double DpiX => bitmap.Dpi.X;
            public double DpiY => bitmap.Dpi.Y;
            public void Freeze() { }

            public void CopyPixels(Array pixels, int stride, int offset)
            {
                var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try
                {
                    bitmap.CopyPixels(new PixelRect(bitmap.PixelSize), handle.AddrOfPinnedObject() + offset, Buffer.ByteLength(pixels) - offset, stride);
                }
                finally { handle.Free(); }
            }

            public static Bitmap Create(int width, int height, double dpiX, double dpiY, System.Windows.Media.WpfPixelFormat format,
                object? palette, Array pixels, int stride)
            {
                var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try
                {
                    return new Bitmap(format.Layout, format.Alpha, handle.AddrOfPinnedObject(), new PixelSize(width, height),
                        new Vector(dpiX, dpiY), stride);
                }
                finally { handle.Free(); }
            }
        }
    }
}

namespace System.IO
{
    // WPF ships this type in WindowsBase.
    public sealed class FileFormatException(string message) : FormatException(message);
}
