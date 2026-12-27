using System.Diagnostics;
using MajdataEdit.Editor;

namespace MajdataEdit;

// Two fingers on the trackpad: the text changes its size, the waveform and the media timeline their scale.
public partial class MainWindow
{
    // Fingers that pinch also slide a little, and macOS reports that as scrolling.
    private static readonly TimeSpan pinchRest = TimeSpan.FromMilliseconds(200);
    private long pinched;
    private double pinchedFontSize;

    private bool IsPinching => pinched != 0 && Stopwatch.GetElapsedTime(pinched) < pinchRest;

    private void AttachPinch()
    {
        void On(InputElement element, Action<double, PointerEventArgs> zoom)
        {
            element.AddHandler(InputElement.PointerTouchPadGestureMagnifyEvent, (_, e) =>
            {
                e.Handled = true;
                zoom(1 + e.Delta.X, e);
                pinched = Stopwatch.GetTimestamp();
            }, RoutingStrategies.Tunnel);
            element.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) => e.Handled |= IsPinching, RoutingStrategies.Tunnel);
        }
        On(FumenContent, (scale, _) =>
        {
            if (!IsPinching) pinchedFontSize = FumenContent.FontSize;
            pinchedFontSize = Math.Clamp(pinchedFontSize * scale, FumenEditorAdapter.SmallestFontSize, FumenEditorAdapter.LargestFontSize);
            if (Math.Abs(pinchedFontSize - FumenContent.FontSize) >= 1) SetEditorFontSize(Math.Round(pinchedFontSize));
        });
        // The playhead is always in the middle, so that is what stays in place.
        On(MusicWave, (scale, _) =>
        {
            deltatime = (float)Math.Clamp(deltatime / scale, 1, 10);
            DrawWave();
        });
        On(MediaTimelinePanel, (scale, e) => MediaTimelinePanel.Pinch(scale, e, isPlaying));
    }
}
