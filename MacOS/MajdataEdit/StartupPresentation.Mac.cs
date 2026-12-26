using System.Windows;

namespace MajdataEdit;

// The paired entrance animation is not part of the macOS editor: both windows show themselves as
// they start, so there is nothing to hide, restore or reveal.
public partial class MainWindow
{
    private static readonly Point? startupPresentationOrigin = null;
    private bool startupPresentationStarted;

    private void RestoreStartupView() { }
    private void RevealStartupEditor() { }

    private async void FinishStartupPresentation()
    {
        if (startupPresentationStarted) return;
        startupPresentationStarted = true;
        Exception? failure = null;
        try
        {
            SendDisplaySettings(background: true);
            await displaySettingsSend.WaitAsync(TimeSpan.FromSeconds(15));
        }
        catch (Exception exception)
        {
            failure = exception;
        }
        startupViewAligned = true;
        QueueNotePreview();
        if (failure != null && IsLoaded)
            MessageBox.Show(this, failure.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
