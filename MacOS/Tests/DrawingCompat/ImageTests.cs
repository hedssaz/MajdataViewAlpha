using System.Runtime.InteropServices;
using SkiaSharp;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

internal static partial class Program
{
    private static void BitmapChecks()
    {
        const int stride = 20;
        var buffer = Marshal.AllocHGlobal(2 * stride);
        try
        {
            Marshal.WriteInt32(buffer, 16, 9876);
            using (var bmp = new Bitmap(4, 2, stride, PixelFormat.Format32bppArgb, buffer))
            {
                using var g = Graphics.FromImage(bmp);
                g.Clear(Color.FromArgb(128, 255, 0, 128));
                g.Flush();
                Check(bmp.BitmapData.GetPixels() == buffer && Marshal.ReadInt32(buffer, 16) == 9876
                    && (uint)Marshal.ReadInt32(buffer, stride + 8) == 0x80800040, "Direct premul BGRA with stride");
                var bits = bmp.LockBits(new Rectangle(1, 0, 2, 2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                Check((uint)Marshal.ReadInt32(bits.Scan0, bits.Stride + 4) == 0x80ff0080, "Straight ARGB readback");
                bmp.UnlockBits(bits);
            }
            Check((uint)Marshal.ReadInt32(buffer) == 0x80800040, "Buffer after Dispose");
        }
        finally { Marshal.FreeHGlobal(buffer); }

        using var premul = Surface(2, 2);
        using (var painter = Graphics.FromImage(premul))
            painter.Clear(Color.FromArgb(64, 255, 0, 0));
        Check(Marshal.ReadInt32(premul.BitmapData.GetPixels()) == 0x40400000, "PArgb storage");
        var read = premul.LockBits(new Rectangle(0, 0, 2, 2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        Check(Marshal.ReadInt32(read.Scan0) == 0x40ff0000, "PArgb to straight alpha");
        premul.UnlockBits(read);

        using var png = new Bitmap(Template("Master"));
        using var img = Image.FromFile(Template("Master"));
        using var stream = File.OpenRead(Template("Master"));
        using var decoded = Image.FromStream(stream);
        Check(stream.CanRead && decoded.Width == 341 && img.Height == 588 && png.BitmapData.ColorType == SKColorType.Bgra8888,
            "PNG decoding and stream ownership");
        var before = png.GetPixel(42, 130);
        png.RotateFlip(RotateFlipType.RotateNoneFlipX);
        Check(png.GetPixel(298, 130) == before, "Horizontal flip");
        try { using var missing = Image.FromFile(Template("absent")); throw new Exception("Missing image"); }
        catch (FileNotFoundException) { }
        try { using var invalid = Image.FromStream(new MemoryStream([1, 2, 3])); throw new Exception("Invalid image"); }
        catch (ArgumentException) { }
    }

    private static void ImageChecks()
    {
        using var src = Surface(192, 128);
        using var dst = Surface(32, 32);
        using var source = Graphics.FromImage(src);
        using var g = Graphics.FromImage(dst);
        using var attributes = new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix([
            [0, 0, 1, 0, 0], [1, 0, 0, 0, 0], [0, 1, 0, 0, 0], [0, 0, 0, 1, 0], [.2f, -.1f, 0, 0, 1]
        ]));
        source.Clear(Color.FromArgb(40, 80, 160));
        g.DrawImage(src, new Rectangle(0, 0, 32, 32), 0, 0, 32, 32, GraphicsUnit.Pixel, attributes);
        var pixel = dst.GetPixel(5, 5);
        Check(pixel.R == 131 && pixel.G is 134 or 135 && pixel.B == 40 && pixel.A == 255, $"Color matrix {pixel}");

        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using var white = new SolidBrush(Color.White);
        using var black = new SolidBrush(Color.Black);
        source.Clear(Color.Red);
        source.FillRectangle(black, 32, 0, 128, 128);
        for (int x = 32; x < 160; x += 4) source.FillRectangle(white, x, 0, 1, 128);
        g.DrawImage(src, new RectangleF(0, 0, 8, 8), new RectangleF(32, 0, 128, 128), GraphicsUnit.Pixel);
        for (int x = 0; x < 8; x++)
        {
            pixel = dst.GetPixel(x, 3);
            Near(pixel.G, 64, "Prefiltered stripes", 2);
            Check(pixel.R == pixel.G, "Downsample seam");
        }
        g.DrawImage(src, new RectangleF(0, 0, 32, 32), new RectangleF(32, 0, 4, 4), GraphicsUnit.Pixel);
        Check(dst.GetPixel(0, 5).G == 255 && dst.GetPixel(31, 5).R == 0, "Cubic atlas edges");
        var middle = dst.GetPixel(4, 5).G;
        Check(middle is > 200 and < 236, $"Cubic step response {middle}");
    }

    private static void PathChecks(PrivateFontCollection fonts)
    {
        using var curve = new GraphicsPath();
        curve.Path.MoveTo(0, 0);
        curve.Path.QuadTo(50, 100, 100, 0);
        Near(curve.GetBounds().Bottom, 50, "Quadratic tight bounds");
        using var path = new GraphicsPath();
        using var fmt = StringFormat.GenericTypographic;
        path.AddString("3489/", fonts.Families[1], 0, 18, PointF.Empty, fmt);
        var before = path.GetBounds();
        using var move = new Matrix();
        move.Translate(122 - before.Left, 531.5f - before.Bottom);
        path.Transform(move);
        Near(path.GetBounds().Bottom, 531.5f, "Score baseline");
        Check(before.Width > 40 && before.Height > 10, "Text outlines");
    }
}
