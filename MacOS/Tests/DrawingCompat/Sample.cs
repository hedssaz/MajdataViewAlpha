using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

internal static partial class Program
{
    private static void Sample(PrivateFontCollection fonts, string path)
    {
        using var bitmap = Surface(341, 588);
        using var g = Graphics.FromImage(bitmap);
        using var bg = Image.FromFile(Template("dx/DxBase"));
        using var overlay = Image.FromFile(Template("dx/DxOverlay"));
        using var sheet = new Bitmap(Path.Combine(Root, "Assets/SongDetailParts/UI_NUM_MLevel_04.png"));
        g.DrawImageUnscaled(bg, 0, 0);
        DrawWave(g);
        g.DrawImageUnscaled(overlay, 0, 0);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(sheet, new RectangleF(261, 353, 36, 45), new RectangleF(48, 0, 48, 60), GraphicsUnit.Pixel);
        g.DrawImage(sheet, new RectangleF(285, 353, 36, 45), new RectangleF(0, 60, 48, 60), GraphicsUnit.Pixel);

        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        var families = fonts.Families;
        using var fmt = StringFormat.GenericTypographic;
        fmt.FormatFlags |= StringFormatFlags.NoWrap;
        fmt.LineAlignment = StringAlignment.Center;
        void Label(string text, int family, float size, RectangleF box, Color color, StringAlignment alignment = StringAlignment.Center)
        {
            using var font = new Font(families[family], size, FontStyle.Regular, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            fmt.Alignment = alignment;
            g.DrawString(text, font, brush, box, fmt);
        }
        Label("谱面 한글 Test", 0, 24, new(3, 408, 335, 45), Color.White);
        Label("Majdata Edit", 1, 17, new(3, 453, 335, 36), Color.White);
        Label("3489 / 3489", 1, 15, new(112, 519, 107, 26), Color.White);
        Label("星轨", 2, 16, new(12, 561, 190, 22), Color.FromArgb(17, 61, 103), StringAlignment.Near);
        Label("174", 0, 15, new(282, 559, 43, 24), Color.FromArgb(28, 34, 62), StringAlignment.Far);
        bitmap.Save(path, ImageFormat.Png);
    }

    private static void DrawWave(Graphics g)
    {
        var state = g.Save();
        g.TranslateTransform(31, 79);
        g.SetClip(new RectangleF(0, 0, 281, 281), CombineMode.Intersect);
        g.SmoothingMode = SmoothingMode.None;
        using var background = new SolidBrush(Color.FromArgb(17, 22, 40));
        g.FillRectangle(background, 0, 0, 281, 281);
        using var grid = new Pen(Color.FromArgb(52, 63, 94));
        using var beat = new Pen(Color.FromArgb(255, 220, 45));
        using var text = new SolidBrush(Color.FromArgb(212, 223, 255));
        using var font = new Font("Consolas", 11, FontStyle.Regular, GraphicsUnit.Pixel);
        for (int x = 12; x < 281; x += 64)
        {
            g.DrawLine(grid, x, 24, x, 256);
            g.DrawLine(beat, x, 24, x, 34);
            g.DrawString($"{48 + x / 64:D3}", font, text, x - 11, 6);
        }
        using var wave = new Pen(Color.FromArgb(66, 115, 171));
        for (int x = 0; x < 281; x += 2)
        {
            double pulse = Math.Exp(-((x + 20) % 32) / 13d);
            float h = (float)((12 + 82 * pulse) * (.62 + .38 * Math.Cos(1.7 * x)));
            g.DrawLine(wave, x, 140 - h, x, 140 + h);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var curve = new Pen(Color.FromArgb(168, 246, 200), 1.6f);
        using var ghost = new Pen(Color.FromArgb(190, 168, 246, 200), 1.6f) { DashStyle = DashStyle.Dash };
        var points = Enumerable.Range(0, 193).Select(i =>
            new PointF(44 + i, 142 + 68 * MathF.Cos(MathF.PI * i / 96))).ToArray();
        g.DrawLines(ghost, points[..49]);
        g.DrawLines(curve, points[48..]);
        using var ring = new Pen(Color.FromArgb(255, 95, 176), 3.5f);
        using var each = new Pen(Color.Gold, 3.5f);
        using var gloss = new Pen(Color.White, 1);
        for (int i = 0; i <= 192; i += 32)
        {
            var p = points[i];
            g.FillEllipse(background, p.X - 6, p.Y - 6, 12, 12);
            g.DrawEllipse(i % 96 == 0 ? each : ring, p.X - 6, p.Y - 6, 12, 12);
            g.DrawArc(gloss, p.X - 6, p.Y - 6, 12, 12, 205, 105);
        }
        g.DrawString("00:16.552", font, text, 11, 258);
        g.Restore(state);
    }
}
