using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using SkiaSharp;

internal static partial class Program
{
    private static readonly string Root = Path.GetFullPath("../../../../../../", AppContext.BaseDirectory);
    private static string FontFile(string file) => Path.Combine(Root, "Fonts", file + ".otf");
    private static string Template(string file) => Path.Combine(Root, "Assets/Resources/SongDetailTemplates", file + ".png");
    private static Bitmap Surface(int w, int h) => new(w, h, PixelFormat.Format32bppPArgb);

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static void Near(float actual, float expected, string name, float tolerance = .01f) =>
        Check(MathF.Abs(actual - expected) <= tolerance, $"{name}: {actual} != {expected}");

    private static void Main(string[] args)
    {
        using var fonts = new PrivateFontCollection();
        foreach (var name in new[] { "FOT-Seurat Pro DB", "MajdataUIRounded-Regular", "GenSenRounded2TW-R", "FOT-NewRodin Pro EB" })
            fonts.AddFontFile(FontFile(name));

        FontChecks(fonts);
        TextChecks(fonts);
        StrokeChecks();
        ClipChecks();
        BitmapChecks();
        ImageChecks();
        PathChecks(fonts);
        Directory.CreateDirectory(args[0]);
        var path = Path.Combine(args[0], "DrawingCompat.png");
        Sample(fonts, path);
        using var png = new Bitmap(path);
        Check(png.Width == 341 && png.Height == 588, "PNG dimensions");
        Console.WriteLine($"Passed · {path}");
    }

    private static void FontChecks(PrivateFontCollection fonts)
    {
        var families = fonts.Families;
        Check(families.Select(f => f.GetName(1033)).SequenceEqual(
            ["FOT-NewRodin Pro EB", "FOT-Seurat Pro DB", "GenSenRounded2 TW R", "Majdata UI Rounded"]), "English name order");
        var rodin = families[0];
        Check(rodin.GetEmHeight(FontStyle.Regular) == 1000 && rodin.GetCellAscent(FontStyle.Regular) == 1251,
            "NewRodin Windows metrics");
        using var font = new Font(rodin, 40, FontStyle.Regular, GraphicsUnit.Pixel);
        using var bitmap = Surface(200, 100);
        using var g = Graphics.FromImage(bitmap);
        Near(g.MeasureString("面", font).Height, 63.48f, "Win ascent + descent");
        using var fmt = StringFormat.GenericTypographic;
        var runs = font.Layout("面谱한𠮷T", new RectangleF(0, 0, 200, 100), fmt).ToArray();
        Check(runs.Length == 3 && runs[1].Text == "谱한𠮷" && runs[1].Font.Typeface.Handle == families[2].Face.Handle
            && runs[0].Font == font.Primary && runs[2].Font == font.Primary, "Private scalar fallback");
        foreach (var run in runs) Near(run.Baseline, 50.04f, "Shared baseline");
        using var seurat = new Font(families[1], 30, FontStyle.Regular, GraphicsUnit.Pixel);
        Check(seurat.ForScalar('谱').Typeface.Handle == families[2].Face.Handle, "Seurat fallback");
        using var onlyRodin = new PrivateFontCollection();
        onlyRodin.AddFontFile(FontFile("FOT-NewRodin Pro EB"));
        using var single = new Font(onlyRodin.Families[0], 21, FontStyle.Regular, GraphicsUnit.Pixel);
        Check(single.ForScalar('한').GetGlyph('한') != 0 && single.ForScalar('谱').GetGlyph('谱') != 0, "System fallback");
        var fallback = font.ForScalar('谱');
        var korean = single.ForScalar('한');
        using var brush = new SolidBrush(Color.White);
        for (int i = 0; i < 300; i++)
        {
            g.DrawString("T谱", font, brush, 0, 0);
            var repeated = font.Layout("T谱", RectangleF.Empty, null).ToArray();
            Check(repeated[0].Font == runs[0].Font && repeated[1].Font == fallback &&
                single.ForScalar('한') == korean, "Reused font instances");
        }
        foreach (var (name, target) in new[] { ("Consolas", "Menlo"), ("Cascadia Mono", "Menlo"),
                     ("Segoe UI", "Helvetica Neue"), ("Missing Majdata Font", "PingFang SC") })
        {
            using var named = new Font(name, 12);
            Check(named.Primary.Typeface.FamilyName == target, name);
            Near(named.Primary.Size, 16, "96 dpi");
        }
        using var generic = new Font(FontFamily.GenericSansSerif, 18, FontStyle.Regular, GraphicsUnit.Pixel);
        Check(generic.Primary.Typeface.FamilyName == "PingFang SC" && generic.Primary.GetGlyph('谱') != 0, "Generic sans");
        using var bold = new Font(families[2], 21, FontStyle.Bold, GraphicsUnit.Pixel);
        Check(bold.Primary.Embolden && !font.Primary.Embolden && bold.Primary.Size == 21, "Synthetic bold and pixel units");
    }

    private static Rectangle Ink(Bitmap bitmap)
    {
        int l = bitmap.Width, t = bitmap.Height, r = -1, b = -1;
        for (int y = 0; y < bitmap.Height; y++)
        for (int x = 0; x < bitmap.Width; x++)
        {
            if (bitmap.GetPixel(x, y).A < 8) continue;
            l = Math.Min(l, x); t = Math.Min(t, y);
            r = Math.Max(r, x); b = Math.Max(b, y);
        }
        return Rectangle.FromLTRB(l, t, r + 1, b + 1);
    }

    private static void TextChecks(PrivateFontCollection fonts)
    {
        using var bitmap = Surface(220, 140);
        using var g = Graphics.FromImage(bitmap);
        using var brush = new SolidBrush(Color.White);
        using var font = new Font(fonts.Families[0], 36, FontStyle.Regular, GraphicsUnit.Pixel);
        using var fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
        float Width(string s) => g.MeasureString(s, font, PointF.Empty, fmt).Width;
        Near(g.MeasureString("面", font).Width - Width("面"), 12, "Side bearings");
        Near(Width("面  "), Width("面"), "Trim spaces");
        fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        Near(Width("面  ") - Width("面"), font.Primary.MeasureText("  "), "Trailing spaces");
        g.DrawString("面", font, brush, 10, 10);
        var padded = Ink(bitmap);
        Rectangle Draw(string s, RectangleF box)
        {
            g.Clear(Color.Transparent);
            g.DrawString(s, font, brush, box, fmt);
            return Ink(bitmap);
        }
        var box = new RectangleF(10, 10, 200, 120);
        var near = Draw("面", box);
        Near(padded.Left - near.Left, 6, "Left margin", 1);
        Near(near.Top, 10 + 36 * (1.251f - .827f), "NewRodin baseline", 1.5f);
        fmt.Alignment = fmt.LineAlignment = StringAlignment.Center;
        var center = Draw("面", box);
        Near(center.Left - near.Left, (200 - Width("面")) / 2, "Center X", 1);
        Near(center.Top - near.Top, (120 - 36 * 1.587f) / 2, "Center Y", 1);
        fmt.Alignment = StringAlignment.Far;
        fmt.LineAlignment = StringAlignment.Near;
        Near(Draw("面", box).Right, 209, "Right edge", 2);
        fmt.Alignment = StringAlignment.Near;
        var narrow = new RectangleF(10, 10, 40, 120);
        fmt.FormatFlags = StringFormatFlags.NoWrap;
        Check(Draw("面面", narrow).Right <= 50, "Text clip");
        fmt.FormatFlags |= StringFormatFlags.NoClip;
        var wide = Draw("面面", narrow);
        Check(wide.Right > 75 && wide.Bottom == near.Bottom, "NoClip and NoWrap");
        fmt.FormatFlags &= ~StringFormatFlags.NoWrap;
        Check(Draw("面面", narrow).Bottom > near.Bottom + 50, "Wrapped second line");
    }

    private static void StrokeChecks()
    {
        using var bitmap = Surface(32, 32);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.None;
        g.PixelOffsetMode = PixelOffsetMode.Default;
        using var pen = new Pen(Color.Cyan);
        using var brush = new SolidBrush(Color.Cyan);
        g.DrawLine(pen, 4, 0, 4, 32);
        g.DrawLine(pen, 0, 7, 32, 7);
        g.FillRectangle(brush, 11, 12, 3, 5);
        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            bool ink = x == 4 || y == 7 || (x >= 11 && x < 14 && y >= 12 && y < 17);
            Check(bitmap.GetPixel(x,y).ToArgb() == (ink ? Color.Cyan.ToArgb() : 0), $"Grid {x},{y}");
        }
        Check(pen.Paint.StrokeMiter == 10 && pen.Paint.StrokeCap == SKStrokeCap.Butt, "Miter and flat cap");
        g.Clear(Color.Transparent);
        using var dash = new Pen(Color.White, 2) { DashStyle = DashStyle.Dash };
        g.DrawLine(dash, 0, 3, 32, 3);
        dash.DashStyle = DashStyle.Dot;
        g.DrawLine(dash, 0, 8, 32, 8);
        for (int x = 1; x <= 29; x += 2)
        {
            Check((bitmap.GetPixel(x, 3).A == 255) == (x % 8 < 6), $"Dash {x}");
            Check((bitmap.GetPixel(x, 8).A == 255) == (x % 4 < 2), $"Dot {x}");
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawLine(pen, 2, 14, 28, 14);
        Check(bitmap.GetPixel(10, 14).A == 255 && bitmap.GetPixel(10, 13).A == 0, "AA center");
        g.DrawLine(pen, 2, 20.5f, 28, 20.5f);
        Near(bitmap.GetPixel(10, 20).A, 128, "AA half pixel", 2);
    }

    private static void ClipChecks()
    {
        using var bitmap = Surface(40, 20);
        using var g = Graphics.FromImage(bitmap);
        using var red = new SolidBrush(Color.Red);
        using var blue = new SolidBrush(Color.Blue);
        g.TranslateTransform(2, 0);
        g.ScaleTransform(2, 1);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.SetClip(new RectangleF(0, 0, 5, 20), CombineMode.Intersect);
        var outer = g.Save();
        using (var path = new GraphicsPath())
        {
            path.AddPolygon([new(8, 0), new(16, 0), new(16, 20), new(8, 20)]);
            g.SetClip(path);
        }
        var inner = g.Save();
        g.SetClip(new RectangleF(10, 0, 10, 10), CombineMode.Intersect);
        g.FillRectangle(red, -5, 0, 30, 20);
        Check(Ink(bitmap) == new Rectangle(22, 0, 12, 10), "Replace then intersect inside Save");
        g.Restore(inner);
        g.FillRectangle(red, 0, 10, 20, 10);
        Check(bitmap.GetPixel(19, 15).R == 255 && bitmap.GetPixel(17, 15).A == 0, "Restored path");
        g.TranslateTransform(20, 0);
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Restore(outer);
        g.FillRectangle(blue, 1, 0, 15, 20);
        Check(bitmap.GetPixel(3, 1).A == 0 && bitmap.GetPixel(4, 1).B == 255 &&
            bitmap.GetPixel(11, 1).B == 255 && bitmap.GetPixel(12, 1).A == 0, "Restored transform and clip");
        Check(g.TextRenderingHint == TextRenderingHint.AntiAliasGridFit && g.SmoothingMode == SmoothingMode.Default &&
            g.InterpolationMode == InterpolationMode.Default, "Restored rendering state");
    }
}
