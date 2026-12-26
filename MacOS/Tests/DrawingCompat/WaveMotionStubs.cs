using System.Drawing;

namespace MajdataEdit;

internal sealed class SimaiTimingPoint;
internal record SimaiNote(bool isTrajectoryOnly, bool isDZone, int startPosition);

internal static class SimaiProcess
{
    public static readonly object svTable = new();
}

internal static class ThemeManager
{
    public static bool CurrentIsLight => false;
}

internal class NoteMonitor
{
    internal record Entry(string Type, bool Body, SimaiNote Note);
    internal record Result(double Appearance, double End, Plot[] Plots);
    internal record Plot(string[] Channels, double[][] Values, double? Spawn, double? Destroy, bool[]? Inactive);
    internal static Entry[] Entries(SimaiTimingPoint timing) => [];
    internal Result Sample(Entry entry) => new(0, 0, []);
}

public partial class MainWindow
{
    private readonly (float playSpeed, float touchSpeed, float starSpeed) editorSetting = (1, 1, 1);
    private const int wavePaintHeight = 120;
    private static readonly Color WaveSpawnMarkerColor = Color.PaleGreen;
    private NoteMonitor GetNoteMonitorModel() => new();
    private static float WaveNoteY(float position, int height) => position * height / 9;
    private static void DrawScrollSpawnGlyph(Graphics graphics, SimaiNote note, float x, float y) { }

    private record WaveViewport(double StartTime, double EndTime)
    {
        public double Duration => EndTime - StartTime;
        public float DurationToPixels(double duration) => (float)duration * 100;
        public float TimeToX(double time) => DurationToPixels(time - StartTime);
        public bool Contains(double time) => time >= StartTime && time <= EndTime;
    }
}
