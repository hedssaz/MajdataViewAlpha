namespace MajdataEdit;

// The course of the entrance animation: the times and curves of the Windows original. A curve is given
// by the control heights of a cubic Bézier over even time, which is how Core Animation takes it, and
// which describes these polynomials exactly.
internal static class EntranceMotion
{
    internal readonly record struct Curve(double First, double Second)
    {
        internal double At(double time)
        {
            var rest = 1 - time;
            return 3 * rest * rest * time * First + 3 * rest * time * time * Second + time * time * time;
        }
    }

    // The editor grows out of the pet, then rests in the centre until its phase is over.
    internal const double ArrivalPhase = .76, Arrival = .48, StartScale = .08;
    // View is squeezed out by a tenth of its width, then both spring to their places.
    internal const double ReleasePhase = .62, SqueezePart = .35, SqueezedWidth = .1, Rebound = 2.4;
    internal const double ViewAppears = .1;

    internal static readonly Curve Smoothstep = new(0, 1);
    internal static readonly Curve Squeeze = new(0, 1 / 3d);
    internal static readonly Curve Spring = new((Rebound + 3) / 3, 1);
    // How the overlay's shadow goes while the shadow of the real window comes evenly. Two half shadows
    // are lighter than a whole one, so the old one has to stay a little longer.
    internal static readonly Curve ShadowFade = new(1 / 6d, 1 / 3d);

    // Where the editor waits, at the height of its final place.
    internal static Point Centre(Rect editor, Rect workArea) =>
        new(workArea.X + (workArea.Width - editor.Width) / 2, editor.Y);

    // How far View is from behind the editor towards its place when the squeeze ends.
    internal static double Squeezed(Rect view, double centre)
    {
        var way = Math.Abs(centre - view.X);
        return way == 0 ? 0 : Math.Min(1, view.Width * SqueezedWidth / way);
    }
}
