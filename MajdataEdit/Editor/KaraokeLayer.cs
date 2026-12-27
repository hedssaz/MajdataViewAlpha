using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
#if !MACOS
using DrawnElement = System.Windows.FrameworkElement;
#endif

namespace MajdataEdit.Editor;

// Colours the notes that are being played, on top of the text. The text itself is not touched.
internal sealed class KaraokeLayer : DrawnElement
{
    private const double EdgeWidth = 12, TintOpacity = .2, TrackOpacity = .09;

    // The visible part of one piece of text, in one row. Positions belong to the document, not to the scrolled view.
    private sealed record Row(double X, double Width, double Top, double Bottom, FormattedText Text, double TextTop);
    private sealed record Rows(object Lines, Row[] Head, Row[] Body);

    private readonly TextEditor editor;
    private readonly TextView view;
    private readonly List<KaraokeTimeline.Span> active = new();
    private readonly Dictionary<KaraokeTimeline.Span, Rows> placed = new();
    private readonly Dictionary<KaraokeColor, (Brush Text, Brush Tint, Brush Track, Brush Edge)> brushes = new();
    private static readonly Geometry star = Geometry.Parse("M0,-1 L0.282,-0.388 L0.951,-0.309 L0.457,0.148 L0.588,0.809 L0,0.48 L-0.588,0.809 L-0.457,0.148 L-0.951,-0.309 L-0.282,-0.388 Z");
    private KaraokeTimeline? timeline;
    private double time;

    internal KaraokeLayer(TextEditor editor)
    {
        this.editor = editor;
        view = editor.TextArea.TextView;
        IsHitTestVisible = false;
        ClipToBounds = true;
        view.InsertLayer(this, KnownLayer.Text, LayerInsertionPosition.Above);
        void Moved() { if (active.Count > 0) InvalidateVisual(); }
        view.VisualLinesChanged += (_, _) => Moved();
        view.ScrollOffsetChanged += (_, _) => Moved();
        ThemeManager.ThemeChanged += () => { brushes.Clear(); placed.Clear(); Moved(); };
    }

    // Costs nothing while no note is lit.
    internal void Show(KaraokeTimeline? value, double now)
    {
        if (ReferenceEquals(value, timeline) && now == time) return;
        if (!ReferenceEquals(value, timeline)) placed.Clear();
        (timeline, time) = (value, now);
        var before = active.Count;
        if (timeline == null) active.Clear();
        else timeline.Find(time, active);
        if (before + active.Count > 0) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        if (active.Count == 0 || !view.VisualLinesValid) return;
        foreach (var gone in placed.Keys.Where(span => !active.Contains(span)).ToArray()) placed.Remove(gone);
        foreach (var span in active)
        {
            if (!placed.TryGetValue(span, out var rows) || !ReferenceEquals(rows.Lines, view.VisualLines))
                placed[span] = rows = new Rows(view.VisualLines, Place(span.Head, span.HeadColor), Place(span.Body, span.BodyColor));
            var opacity = span.Opacity(time);
            foreach (var row in rows.Head) Fill(context, row, row.Width, span.HeadColor, opacity);
            FillBody(context, span, rows.Body, opacity);
        }
    }

    private void FillBody(DrawingContext context, KaraokeTimeline.Span span, Row[] rows, double opacity)
    {
        var progress = span.Progress(time);
        var left = rows.Sum(row => row.Width) * progress;
        var moving = progress < 1 && time >= span.FillStart;
        foreach (var row in rows)
        {
            if (progress < 1) context.DrawRoundedRectangle(Paint(span.BodyColor).Track, null, Area(row, row.Width), 3, 3);
            if (left <= 0 && !(moving && ReferenceEquals(row, rows[0]))) continue;
            var width = Math.Min(left, row.Width);
            if (width > 0) Fill(context, row, width, span.BodyColor, opacity);
            left -= row.Width;
            if (!moving || left > 0) continue;
            var area = Area(row, width);
            var edge = Math.Min(EdgeWidth, width);
            if (edge > 0) context.DrawRectangle(Paint(span.BodyColor).Edge, null, new Rect(area.Right - edge, area.Top, edge, area.Height));
            if (span.IsSlide) DrawStar(context, new Point(area.Right, area.Bottom), span.BodyColor);
            left = -1;
            moving = false;
        }
    }

    private void Fill(DrawingContext context, Row row, double width, KaraokeColor color, double opacity)
    {
        var area = Area(row, width);
        var (text, tint, _, _) = Paint(color);
        void Draw()
        {
            context.DrawRoundedRectangle(tint, null, Area(row, row.Width), 3, 3);
            context.DrawText(row.Text, new Point(area.X, row.TextTop - view.ScrollOffset.Y));
        }
#if MACOS
        using var faded = context.PushOpacity(opacity);
        using var clipped = context.PushClip(area);
        Draw();
#else
        context.PushOpacity(opacity);
        context.PushClip(new RectangleGeometry(area));
        Draw();
        context.Pop();
        context.Pop();
#endif
    }

    private void DrawStar(DrawingContext context, Point center, KaraokeColor color)
    {
        var size = editor.FontSize * .36;
        var place = new MatrixTransform(new Matrix(size, 0, 0, size, center.X, center.Y));
#if MACOS
        using var moved = context.PushTransform(place);
        context.DrawGeometry(Paint(color).Text, null, star);
#else
        context.PushTransform(place);
        context.DrawGeometry(Paint(color).Text, null, star);
        context.Pop();
#endif
    }

    private Rect Area(Row row, double width) =>
        new(row.X - view.ScrollOffset.X, row.Top - view.ScrollOffset.Y, width, row.Bottom - row.Top);

    private Row[] Place(NoteTextRanges.Piece[] pieces, KaraokeColor color)
    {
        var rows = new List<Row>();
        var typeface = new Typeface(editor.FontFamily, editor.FontStyle, editor.FontWeight, FontStretches.Normal);
        foreach (var piece in pieces)
        {
            if (view.GetVisualLine(piece.Line + 1) is not { } line) continue;
            var start = view.Document.GetLineByNumber(piece.Line + 1).Offset + piece.Column - line.FirstDocumentLine.Offset;
            var (from, to) = (line.GetVisualColumn(start), line.GetVisualColumn(start + piece.Length));
            foreach (var row in line.TextLines)
            {
                var first = line.GetTextLineVisualStartColumn(row);
                var (rowFrom, rowTo) = (Math.Max(from, first), Math.Min(to, first + row.Length));
                if (rowFrom >= rowTo) continue;
                var x = line.GetTextLineVisualXPosition(row, rowFrom);
                var part = line.GetRelativeOffset(rowFrom);
                var text = new FormattedText(view.Document.GetText(line.FirstDocumentLine.Offset + part, line.GetRelativeOffset(rowTo) - part),
                    CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, editor.FontSize, Paint(color).Text, VisualTreeHelper.GetDpi(editor).PixelsPerDip);
                rows.Add(new Row(x, line.GetTextLineVisualXPosition(row, rowTo) - x,
                    line.GetTextLineVisualYPosition(row, VisualYPosition.TextTop), line.GetTextLineVisualYPosition(row, VisualYPosition.TextBottom),
                    text, line.GetTextLineVisualYPosition(row, VisualYPosition.Baseline) - text.Baseline));
            }
        }
        return rows.ToArray();
    }

    private (Brush Text, Brush Tint, Brush Track, Brush Edge) Paint(KaraokeColor color)
    {
        if (brushes.TryGetValue(color, out var known)) return known;
        var light = ThemeManager.CurrentIsLight;
        var (text, glow) = color switch
        {
            KaraokeColor.Tap => (light ? 0xC2146Cu : 0xFF8CC4u, 0xFF5FB0u),
            KaraokeColor.Slide => (light ? 0x00708Cu : 0x6FE9FFu, 0x28C4FFu),
            KaraokeColor.Each => (light ? 0x856000u : 0xFFE15Cu, 0xFFC800u),
            KaraokeColor.Break => (light ? 0xB84300u : 0xFFA25Cu, 0xFF7A1Au),
            KaraokeColor.Touch => (light ? 0x1557C9u : 0x7FB8FFu, 0x3C8CFFu),
            _ => (light ? 0x5E5A66u : 0xC9C6D0u, 0xA09CA8u)
        };
        static Color Rgb(uint value, double opacity = 1) =>
            Color.FromArgb((byte)Math.Round(255 * opacity), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
        static Brush Solid(Color value) { var brush = new SolidColorBrush(value); brush.Freeze(); return brush; }
        var edge = new LinearGradientBrush();
        edge.GradientStops.Add(new GradientStop(Rgb(glow, 0), 0));
        edge.GradientStops.Add(new GradientStop(Rgb(glow, .55), 1));
#if MACOS
        edge.EndPoint = new Avalonia.RelativePoint(1, 0, Avalonia.RelativeUnit.Relative);
#else
        edge.EndPoint = new Point(1, 0);
#endif
        edge.Freeze();
        return brushes[color] = (Solid(Rgb(text)), Solid(Rgb(glow, TintOpacity)), Solid(Rgb(glow, TrackOpacity)), edge);
    }
}
