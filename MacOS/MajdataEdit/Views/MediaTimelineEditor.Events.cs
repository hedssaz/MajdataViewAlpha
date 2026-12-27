namespace MajdataEdit;

public partial class MediaTimelineEditor
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        this.PreviewKeyDown += Timeline_PreviewKeyDown;
        this.Drop += Timeline_Drop;
        ToolbarButtonsScroll.ScrollChanged += ToolbarButtonsScroll_ScrollChanged;
        ToolbarScrollBar.Scroll += ToolbarScrollBar_Scroll;
        ZoomSlider.ValueChanged += (sender, e) => ZoomSlider_ValueChanged(sender!, new(e.OldValue, e.NewValue));
        TimelineScroll.PreviewMouseWheel += TimelineScroll_PreviewMouseWheel;
        TimelineCanvas.PreviewMouseLeftButtonDown += TimelineCanvas_MouseLeftButtonDown;
        TimelineCanvas.PreviewMouseRightButtonDown += TimelineCanvas_PreviewMouseRightButtonDown;
        TimelineCanvas.PreviewMouseMove += TimelineCanvas_MouseMove;
        TimelineCanvas.PreviewMouseLeftButtonUp += TimelineCanvas_MouseLeftButtonUp;
    }

    private double pinchedScale;
    private bool pinchQueued;

    // Once per frame, because every step draws all clips and beats again. The time below the pointer stays in place,
    // or the playhead during playback.
    internal void Pinch(double scale, PointerEventArgs e, bool playing)
    {
        pinchedScale = Math.Clamp((pinchQueued ? pinchedScale : pixelsPerSecond) * scale, ZoomSlider.Minimum, ZoomSlider.Maximum);
        if (pinchQueued) return;
        pinchQueued = true;
        var x = e.GetPosition(TimelineScroll).X;
        MajdataMac.FrameClock.Request(() =>
        {
            pinchQueued = false;
            var offset = TimelineScroll.HorizontalOffset;
            var time = playing ? playhead : (offset + x) / pixelsPerSecond;
            var place = time * pixelsPerSecond - offset;
            ZoomSlider.Value = pinchedScale;
            TimelineScroll.UpdateLayout();
            TimelineScroll.ScrollToHorizontalOffset(Math.Max(0, time * pixelsPerSecond - place));
        });
    }
}
