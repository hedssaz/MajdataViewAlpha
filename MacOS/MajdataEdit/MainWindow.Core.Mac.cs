using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using MajdataCore;
using Color = System.Drawing.Color;
using Pen = System.Drawing.Pen;
using Size = Avalonia.Size;

namespace MajdataEdit;

public partial class MainWindow
{
    // Settings files written on Windows, the bundled one included, store its defaults explicitly.
    // Command+Shift+Z is redo here, and Mac keyboards have no Insert key.
    private static void ReplaceWindowsShortcuts(EditorSetting settings)
    {
        var defaults = new EditorSetting();
        if (settings.SendViewerKey.Equals("Ctrl+Shift+Z", StringComparison.OrdinalIgnoreCase)) settings.SendViewerKey = defaults.SendViewerKey;
        if (settings.OverwriteKey.Equals("Insert", StringComparison.OrdinalIgnoreCase)) settings.OverwriteKey = defaults.OverwriteKey;
    }

    // For development: --open-chart <folder> opens that chart instead of the last one and skips
    // the recovery prompt.
    private static string? ChartArgument
    {
        get
        {
            var arguments = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(arguments, "--open-chart");
            return index >= 0 && index + 1 < arguments.Length ? System.IO.Path.GetFullPath(arguments[index + 1]) : null;
        }
    }

    #region Waveform

    // A bar keeps its Windows width of one unscaled pixel. Lines are not antialiased, so only a
    // whole number of physical pixels keeps the same width while the waveform scrolls.
    private float WaveBarPixels => MathF.Max(1f, MathF.Round((float)waveRasterScaleX));
    private float StrongBeatWidth => MathF.Max(1f, MathF.Round(1.25f * (float)waveRasterScaleX, MidpointRounding.AwayFromZero)) / (float)waveRasterScaleX;

    private static void DrawWaveRing(Graphics graphics, float x, float y, float radius, Color color) =>
        graphics.DrawGlyph(new('o', color.ToArgb(), radius), x, y, static (glyph, key) =>
            PaintWaveRing(glyph, 0, 0, key.Radius, Color.FromArgb(key.Color)));

    private static void DrawWaveDiamond(Graphics graphics, float x, float y, float radius, Color color) =>
        graphics.DrawGlyph(new('d', color.ToArgb(), radius), x, y, static (glyph, key) =>
            PaintWaveDiamond(glyph, 0, 0, key.Radius, Color.FromArgb(key.Color)));

    private static void DrawWaveStar(Graphics graphics, float x, float y, float radius, Color color, float rotation) =>
        graphics.DrawGlyph(new('s', color.ToArgb(), radius, WaveGlyph.Turns(rotation)), x, y, static (glyph, key) =>
            PaintWaveStar(glyph, 0, 0, key.Radius, Color.FromArgb(key.Color), key.Angle));

    private static void DrawWaveArrow(Graphics graphics, float x, float y, float directionX, float directionY, Color color)
    {
        const float reach = 4.3f;
        graphics.DrawGlyph(new('>', color.ToArgb(), reach, WaveGlyph.Turns(MathF.Atan2(directionY, directionX))), x, y, static (glyph, key) =>
        {
            using var outline = new Pen(Color.FromArgb(230, 12, 12, 16), 2.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            using var body = new Pen(Color.FromArgb(key.Color), 2.15f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            PaintWaveArrow(glyph, outline, body, 0, 0, MathF.Cos(key.Angle), MathF.Sin(key.Angle));
        });
    }

    private void DrawWave()
    {
        if (!Dispatcher.CheckAccess())
        {
            if (Interlocked.Exchange(ref waveRedrawQueued, 1) == 0)
                Dispatcher.Post(() => { Interlocked.Exchange(ref waveRedrawQueued, 0); DrawWave(); }, Avalonia.Threading.DispatcherPriority.Render);
            return;
        }
        QueueNoteMonitorRefresh();
        if (waveRaws[0] == null) return;
        // The renderer calls DrawWaveCore at most once per display refresh, however often this runs.
        MusicWave.Source ??= WaveBitmap ??= new MajdataMac.WaveSurface(MeasureWave, DrawWaveCore);
        MusicWave.InvalidateVisual();
    }

    private PixelSize MeasureWave()
    {
        InitWave();
        return new PixelSize(wavePixelWidth, wavePixelHeight);
    }

    #endregion

    #region View window

    // Null when View has its own window.
    private readonly MajdataMac.EmbeddedPreview? embeddedPreview =
        MajdataMac.EmbeddedPreview.Enabled && AlphaSession.Current is { IsBackgroundWorker: false } session ? new(session) : null;

    // Between the text and the tools, above the footer and the waveform.
    private void PlaceEmbeddedPreview(Grid host, Grid editor)
    {
        if (embeddedPreview == null) return;
        host.Children.Remove(editor);
        var row = new Grid { ColumnDefinitions = new("*,5,1.2*") };
        row.ColumnDefinitions[0].MinWidth = 200;
        row.ColumnDefinitions[2].MinWidth = 200;
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent };
        splitter.SetResourceReference(Control.TemplateProperty, "TransparentGridSplitter");
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(embeddedPreview, 2);
        // The menu lies over the top of this row.
        embeddedPreview.Margin = new Thickness(0, 24, 0, 0);
        row.Children.AddRange([editor, splitter, embeddedPreview]);
        host.Children.Add(row);
    }

    private static string? FindMajdataViewExecutable() => ViewApp.Executable;

    private static bool ViewIsVisible() => AlphaSession.Current is { } session && ViewApp.IsVisible(session);

    private void InternalSwitchWindow(bool moveToPlace = true)
    {
        if (embeddedPreview != null || AlphaSession.Current is not { } session) return;
        ViewApp.Activate(session);
        if (moveToPlace) InternalMoveWindow();
    }

    // The windows belong to two apps, so macOS brings only Edit's forward.
    internal void BringViewAlong()
    {
        if (embeddedPreview != null || AlphaSession.Current is not { } session || Native is not { IsVisible: true, WindowState: not WindowState.Minimized } window ||
            window.TryGetPlatformHandle() is not Avalonia.Platform.IMacOSTopLevelPlatformHandle handle) return;
        ViewApp.PlaceBelow(session, MajdataMac.Cocoa.SendInteger(handle.NSWindow, "windowNumber"));
    }

    // Puts View to the left of Edit, as tall as Edit and with a square picture.
    private void InternalMoveWindow()
    {
        // Never resize View while recording; changing frame dimensions breaks the ffmpeg pipe.
        if (embeddedPreview != null || lastEditorState == EditorControlMethod.Record || AlphaSession.Current is not { } session || Native is not { } window) return;
        var frame = window.FrameSize ?? window.ClientSize;
        var titleBar = ViewApp.Read(session) is { } view ? view.Frame.Height - view.Content.Height : frame.Height - window.ClientSize.Height;
        var side = frame.Height - titleBar;
        // On a small display View gives way instead of leaving the screen.
        const double smallest = 320;
        if (window.Screens.ScreenFromWindow(window) is { } screen && Left - screen.WorkingArea.X is >= smallest and var room)
            side = Math.Min(side, room);
        ViewApp.SetContent(session, new Rect(Left - side, Top, side, side));
        BringViewAlong();
    }

    // Centres Edit together with the View that InternalMoveWindow puts beside it.
    private void SetWindowGoldenPosition()
    {
        var area = SystemParameters.WorkArea;
        var frame = Native?.FrameSize ?? new Size(Width, Height);
        var view = Height;
        Left = Math.Max(area.X, Math.Min(area.X + (area.Width - view - frame.Width) / 2 + view, area.Right - frame.Width));
        Top = Math.Max(area.Y, area.Y + (area.Height - frame.Height) / 2);
    }

    #endregion
}
