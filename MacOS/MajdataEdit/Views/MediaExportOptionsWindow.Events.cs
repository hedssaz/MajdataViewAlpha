namespace MajdataEdit;

public partial class MediaExportOptionsWindow
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        // Avalonia's IsCancel maps Escape to Click but does not close the dialog.
        VideoCancelButton.Click += (_, _) => Close();
        AudioCancelButton.Click += (_, _) => Close();
    }
}
