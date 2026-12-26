using System;
using System.IO;
using System.Drawing.Imaging;
using SkiaSharp;

namespace System.Drawing
{
    public enum GraphicsUnit { Point = 3, Pixel = 2 }
    public enum RotateFlipType { RotateNoneFlipX = 4 }

    public abstract class Image : IDisposable
    {
        internal SKBitmap BitmapData { get; }
        public int Width => BitmapData.Width;
        public int Height => BitmapData.Height;

        internal Image(SKBitmap bitmap) => BitmapData = bitmap;
        public static Image FromFile(string path) => new Bitmap(path);
        public static Image FromStream(Stream stream)
        {
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return new Bitmap(Decode(bytes.ToArray()));
        }

        internal static SKImageInfo Info(int width, int height, SKAlphaType alpha = SKAlphaType.Premul)
            => new(width, height, SKColorType.Bgra8888, alpha);

        internal static SKBitmap Decode(byte[] bytes)
        {
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data) ?? throw new ArgumentException("Invalid image");
            var pixels = new SKBitmap(Info(codec.Info.Width, codec.Info.Height));
            if (codec.GetPixels(pixels.Info, pixels.GetPixels()) == SKCodecResult.Success)
                return pixels;
            pixels.Dispose();
            throw new ArgumentException("Image decoding failed");
        }

        public void Save(string filename, ImageFormat format)
        {
            using var output = File.Create(filename);
            if (!BitmapData.Encode(output, SKEncodedImageFormat.Png, 100))
                throw new IOException("PNG encoding failed");
        }

        public void Dispose() => BitmapData.Dispose();
    }

    public sealed class Bitmap : Image
    {
        internal Bitmap(SKBitmap bitmap) : base(bitmap) { }
        public Bitmap(string path) : this(Load(path)) { }

        private static SKBitmap Load(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("Image not found", path);
            return Decode(File.ReadAllBytes(path));
        }

        public Bitmap(int width, int height, PixelFormat format) : this(new SKBitmap(Info(width, height))) { }
        public Bitmap(int width, int height, int stride, PixelFormat format, IntPtr scan0) : this(new SKBitmap())
        {
            if (!BitmapData.InstallPixels(Info(width, height), scan0, stride))
                throw new ArgumentException("Invalid pixel buffer");
        }

        public Color GetPixel(int x, int y) => Color.FromArgb((int)(uint)BitmapData.GetPixel(x, y));

        public void RotateFlip(RotateFlipType rotateFlipType)
        {
            for (int y = 0; y < Height; y++)
            {
                var row = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(
                    BitmapData.GetPixelSpan().Slice(y * BitmapData.RowBytes, Width * 4));
                row.Reverse();
            }
            BitmapData.NotifyPixelsChanged();
        }

        public BitmapData LockBits(Rectangle rect, ImageLockMode flags, PixelFormat format)
        {
            var alpha = format == PixelFormat.Format32bppArgb ? SKAlphaType.Unpremul : SKAlphaType.Premul;
            var copy = new SKBitmap(Info(rect.Width, rect.Height, alpha));
            using var source = BitmapData.PeekPixels();
            if (source.ReadPixels(copy.Info, copy.GetPixels(), copy.RowBytes, rect.X, rect.Y))
                return new BitmapData(copy);
            copy.Dispose();
            throw new ArgumentException("Cannot read pixels");
        }

        public void UnlockBits(BitmapData data) => data.Pixels.Dispose();
    }
}

namespace System.Drawing.Imaging
{
    public enum PixelFormat { Format32bppArgb, Format32bppPArgb }
    public enum ImageLockMode { ReadOnly = 1 }
    public enum ImageFormat { Png }

    public sealed class BitmapData
    {
        internal BitmapData(SKBitmap pixels) => Pixels = pixels;
        internal SKBitmap Pixels { get; }
        public IntPtr Scan0 => Pixels.GetPixels();
        public int Stride => Pixels.RowBytes;
    }

    public sealed class ColorMatrix(float[][] matrix)
    {
        internal float[] ToSkia()
        {
            var values = new float[20];
            for (int channel = 0; channel < 4; channel++)
                for (int input = 0; input < 5; input++)
                    values[channel * 5 + input] = matrix[input][channel];
            return values;
        }
    }

    public sealed class ImageAttributes : IDisposable
    {
        internal SKColorFilter? Filter { get; private set; }
        public void SetColorMatrix(ColorMatrix matrix)
        {
            Filter?.Dispose();
            Filter = SKColorFilter.CreateColorMatrix(matrix.ToSkia());
        }
        public void Dispose() => Filter?.Dispose();
    }
}
