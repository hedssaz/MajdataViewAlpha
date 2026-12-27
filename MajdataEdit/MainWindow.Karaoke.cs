using ICSharpCode.AvalonEdit.Document;
using MajdataEdit.Editor;

namespace MajdataEdit;

public partial class MainWindow
{
    private KaraokeLayer? karaokeLayer;
    private KaraokeTimeline? karaoke;
    private List<SimaiTimingPoint>? karaokeNotes;
    private ITextSourceVersion? karaokeVersion;

    // Called with every new position of the timeline.
    private void ShowKaraoke()
    {
        karaokeLayer ??= new KaraokeLayer(FumenContent);
        var paused = !stopPending && (pausePending || lastEditorState == EditorControlMethod.Pause);
        // An edit ends what is shown while paused. While playing it returns as soon as the new text is read.
        if (isPlaying) karaokeVersion = FumenContent.Document.Version;
        if (!isPlaying && !paused || renderingOffline || isLoading || FollowPlayCheck.IsChecked != true || editorSetting.TextFollowEffect != 0 ||
            !ReferenceEquals(karaokeVersion, FumenContent.Document.Version) || !ReferenceEquals(SimaiProcess.parsedText, GetRawFumenText()))
        {
            karaokeLayer.Show(null, 0);
            return;
        }
        if (!ReferenceEquals(karaokeNotes, SimaiProcess.notelist))
        {
            karaokeNotes = SimaiProcess.notelist;
            karaoke = new KaraokeTimeline(SimaiProcess.parsedText, karaokeNotes, SimaiProcess.waveTimingList);
        }
        // The audio stands on a sample just before the slot it was sent to.
        karaokeLayer.Show(karaoke, GetTimelinePosition() + .002);
    }
}
