using System.Windows;
using System.Windows.Input;

namespace MajdataEdit;

public partial class MainWindow
{
    private bool seekToCaretQueued;

    private void PlaybackFollowCheck_Click(object sender, RoutedEventArgs e)
    {
        editorSetting.PlaybackFollow = PlaybackFollowCheck.IsChecked == true;
        SaveEditorSetting();
        FumenContent.Focus();
    }

    // Only what the user does to move the caret counts. The caret itself also moves with every edit and with the playback.
    private void WatchCaretMoves() =>
        FumenContent.TextArea.AddHandler(Mouse.MouseUpEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers == ModifierKeys.None) QueueSeekToCaret(null);
        }), true);

    private void FollowCaretKey(KeyEventArgs e)
    {
        if (!isPlaying && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) &&
            e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)
            QueueSeekToCaret(FumenContent.CaretOffset);
    }

    // Runs once the text has moved the caret, and once for all the repeats of a held key that came in meanwhile.
    private void QueueSeekToCaret(int? before)
    {
        if (PlaybackFollowCheck.IsChecked != true || seekToCaretQueued) return;
        seekToCaretQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            seekToCaretQueued = false;
            if (FumenContent.CaretOffset != before && FumenContent.SelectionLength == 0) SeekToCaret();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void SeekToCaret()
    {
        if (isLoading || renderingOffline || chartQueueStop != null || !HasLoadedChartDocument() || GetRawFumenText().Length == 0) return;
        var time = GetCaretTimingTime();
        var resume = isPlaying;
        if (resume) TogglePause();
        SetTimelinePosition(time);
        ghostCusorPositionTime = (float)time;
        SimaiProcess.ClearNoteListPlayedState();
        if (resume) TogglePlay();
        else QueueNotePreview();
        DrawWave();
    }
}
