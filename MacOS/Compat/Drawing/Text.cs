using System;
using System.Collections.Generic;
using System.Drawing.Text;
using System.Text;
using SkiaSharp;

namespace System.Drawing;

public enum StringAlignment { Near, Center, Far }
[Flags]
public enum StringFormatFlags { MeasureTrailingSpaces = 0x800, NoWrap = 0x1000, NoClip = 0x4000 }

public sealed class StringFormat : IDisposable
{
    internal bool Typographic { get; private init; }
    public static StringFormat GenericTypographic => new() { Typographic = true, FormatFlags = StringFormatFlags.NoClip };
    public StringFormatFlags FormatFlags { get; set; }
    public StringAlignment Alignment { get; set; }
    public StringAlignment LineAlignment { get; set; }
    public object Clone() => MemberwiseClone();
    public void Dispose() { }
}

public sealed partial class Font
{
    internal readonly record struct Run(SKFont Font, string Text, float X, float Baseline);

    private IEnumerable<(SKFont Face, string Text)> Split(string text)
    {
        SKFont? current = null;
        int start = 0, offset = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var font = ForScalar(rune.Value);
            if (current != null && font != current)
            {
                yield return (current, text[start..offset]);
                start = offset;
            }
            current = font;
            offset += rune.Utf16SequenceLength;
        }
        if (current != null) yield return (current, text[start..]);
    }

    private float Padding(StringFormat? format) => format?.Typographic == true ? 0 : Pixels / 6;
    private static bool Has(StringFormat? format, StringFormatFlags flag) => (format?.FormatFlags & flag) == flag;

    internal float Width(string text, StringFormat? format)
    {
        if (!Has(format, StringFormatFlags.MeasureTrailingSpaces)) text = text.TrimEnd(' ');
        if (text.Length == 0) return 0;
        if (Primary.ContainsGlyphs(text)) return Primary.MeasureText(text) + Padding(format) * 2;
        float width = Padding(format) * 2;
        foreach (var (font, part) in Split(text)) width += font.MeasureText(part);
        return width;
    }

    private IEnumerable<string> Lines(string text, float width, StringFormat? format)
    {
        foreach (var line in text.Split('\n'))
        {
            int start = 0;
            if (width > 0 && !Has(format, StringFormatFlags.NoWrap))
            {
                float used = 0;
                int index = 0;
                foreach (var rune in line.EnumerateRunes())
                {
                    float advance = ForScalar(rune.Value).MeasureText(line.AsSpan(index, rune.Utf16SequenceLength));
                    if (index > start && used + advance > width - 2 * Padding(format))
                    {
                        yield return line[start..index];
                        start = index;
                        used = 0;
                    }
                    used += advance;
                    index += rune.Utf16SequenceLength;
                }
            }
            yield return line[start..];
        }
    }

    private static float Align(float space, StringAlignment? alignment) => alignment switch
    {
        StringAlignment.Center => space / 2,
        StringAlignment.Far => space,
        _ => 0
    };

    internal IEnumerable<Run> Layout(string text, RectangleF box, StringFormat? format)
    {
        var lines = box.Width == 0 && !text.Contains('\n') ? [text] : new List<string>(Lines(text, box.Width, format));
        float baseline = box.Top + Ascent + Align(box.Height - lines.Count * Height, format?.LineAlignment);
        foreach (var line in lines)
        {
            float x = box.Left + Padding(format);
            if (format?.Alignment is StringAlignment.Center or StringAlignment.Far)
                x += Align(box.Width - Width(line, format), format.Alignment);
            foreach (var (font, part) in Split(line))
            {
                yield return new Run(font, part, x, baseline);
                x += font.MeasureText(part);
            }
            baseline += Height;
        }
    }
}

public sealed partial class Graphics
{
    public SizeF MeasureString(string text, Font font) => MeasureString(text, font, PointF.Empty, null);
    public SizeF MeasureString(string text, Font font, PointF origin, StringFormat? format)
    {
        if (text.Length == 0) return SizeF.Empty;
        if (!text.Contains('\n')) return new SizeF(font.Width(text, format), font.Height);
        var lines = text.Split('\n');
        float width = 0;
        foreach (var line in lines) width = Math.Max(width, font.Width(line, format));
        return new SizeF(width, font.Height * lines.Length);
    }

    public void DrawString(string text, Font font, Brush brush, float x, float y) =>
        DrawString(text, font, brush, new PointF(x, y));
    public void DrawString(string text, Font font, Brush brush, PointF origin)
    {
        if (!text.Contains('\n') && font.Primary.ContainsGlyphs(text))
            DrawRun(font.Primary, text, brush, origin.X + font.Pixels / 6, origin.Y + font.Ascent);
        else
            DrawString(text, font, brush, new RectangleF(origin, SizeF.Empty), null);
    }

    private void DrawRun(SKFont font, string text, Brush brush, float x, float baseline)
    {
        font.Hinting = TextRenderingHint == TextRenderingHint.AntiAlias ? SKFontHinting.None : SKFontHinting.Normal;
        canvas.DrawText(text, x, baseline, SKTextAlign.Left, font, brush.Paint);
    }

    public void DrawString(string text, Font font, Brush brush, RectangleF box, StringFormat? format)
    {
        bool clip = box.Width > 0 && box.Height > 0 && (format?.FormatFlags & StringFormatFlags.NoClip) != StringFormatFlags.NoClip;
        if (clip)
        {
            canvas.Save();
            canvas.ClipRect(Rect(box));
        }
        foreach (var run in font.Layout(text, box, format))
            DrawRun(run.Font, run.Text, brush, run.X, run.Baseline);
        if (clip) canvas.Restore();
    }
}
