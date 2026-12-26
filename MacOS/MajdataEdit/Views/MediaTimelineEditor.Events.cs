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
}
