using System.IO;
using System.Windows;
using System.Windows.Controls;
using MajdataCore;
using MajdataEdit.Effects;
using MajdataEdit.Editor;
using Newtonsoft.Json;

namespace MajdataEdit;

/// <summary>The beat at the caret: its text, the commands in front of its notes and when it plays.</summary>
internal sealed record EffectBeat(string Text, int Start, int Caret, EffectSlot Slot, int Line, double Time, float Bpm);

public partial class MainWindow
{
    private sealed record EffectPicture(string Text, double Time, double Settled, bool Loop, bool Caption);

    // Notes further away are not on screen; leaving them out keeps the preview quick.
    private const double EffectNotesBefore = 10, EffectNotesAfter = 8;
    private EffectPicture? effectPicture;
    private int effectGeneration;
    private double effectTimeline;
    private Button? effectButton;
    private Task<bool> effectWorker = Task.FromResult(true);

    internal event Action<string>? EffectPreviewFailed;

    internal bool IsPlaying => isPlaying;
    private bool EffectPreviewActive => effectPicture != null && effectGeneration == viewControlGeneration;

    private void EffectPanel_MenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (!FocusTool<EffectPanel>()) ShowTool(new EffectPanel(this));
    }

    private Button CreateEffectButton()
    {
        var button = CreatePaneButton(GetLocalizedString("EffectPanel"),
            "M10,3 L12.2,9.8 L19,12 L12.2,14.2 L10,21 L7.8,14.2 L1,12 L7.8,9.8 Z M19,2 L19,8 M16,5 L22,5");
        button.Click += EffectPanel_MenuItem_Click;
        return button;
    }

    internal EffectBeat? ReadEffectBeat()
    {
        if (isLoading || !HasLoadedChartDocument()) return null;
        var text = GetRawFumenText();
        var caret = Math.Clamp(fumenEditor.CaretOffset, 0, text.Length);
        var (start, end) = GetTimingSlotBounds(text, caret);
        var time = GetCaretTimingTime();
        var bpm = SimaiProcess.beatDisplayTable.LastOrDefault(point => point.time <= time + 0.001)?.bpm ?? 120f;
        return new EffectBeat(text, start, caret, EffectSlot.Scan(text, start, end), fumenEditor.CurrentLine, time, bpm);
    }

    /// <summary>Changes that share a drag are one step for undo.</summary>
    internal void ChangeEffectText(int start, int length, string replacement, object drag)
    {
        var old = GetRawFumenText().Substring(start, length);
        var same = 0;
        while (same < Math.Min(old.Length, replacement.Length) && old[same] == replacement[same]) same++;
        var tail = 0;
        while (tail < Math.Min(old.Length, replacement.Length) - same && old[^(tail + 1)] == replacement[^(tail + 1)]) tail++;
        var from = fumenEditor.NormalizedToRawOffset(start + same);
        var to = fumenEditor.NormalizedToRawOffset(start + length - tail);
        var undo = FumenContent.Document.UndoStack;
        if (undo.LastGroupDescriptor == drag) undo.StartContinuedUndoGroup(drag);
        else undo.StartUndoGroup(drag);
        FumenContent.Document.Replace(from, to - from, replacement[same..^tail]);
        undo.EndUndoGroup();
    }

    internal void ReturnToText(int caret)
    {
        fumenEditor.Select(caret, 0);
        RestoreEditorFocusAfterVisualInsert();
    }

    internal bool UndoText() => fumenEditor.Undo();

    /// <summary>Shows a changed copy of the chart at one beat. The newest picture wins, the document stays as it is.</summary>
    internal bool PreviewEffect(string text, double time, double settled, bool loop, bool caption)
    {
        if (isPlaying || isLoading || stopPending || pausePending ||
            lastEditorState is not (EditorControlMethod.Stop or EditorControlMethod.Pause)) return false;
        if (!EffectPreviewActive)
        {
            CancelNotePreview();
            effectGeneration = viewControlGeneration;
            effectTimeline = GetTimelinePosition();
            // View holds a changed chart from now on, so playing has to load the real one.
            roomChartNeedsReload = true;
        }
        effectPicture = new EffectPicture(text, time, settled, loop, caption);
        if (effectWorker.IsCompleted)
            pendingNotePreviewSend = effectWorker = ShowEffectPictures(pendingNotePreviewSend);
        return true;
    }

    private async Task<bool> ShowEffectPictures(Task<bool>? before)
    {
        if (before != null) await before;
        var generation = -1;
        var stopped = false;
        EffectPicture? shown = null;
        while (EffectPreviewActive)
        {
            var picture = effectPicture!;
            if (generation != effectGeneration)
            {
                generation = effectGeneration;
                stopped = lastEditorState == EditorControlMethod.Stop;
                shown = null;
            }
            bool sent;
            if (picture != shown)
            {
                var chart = BuildEffectChart(picture);
                var time = (float)(picture.Loop ? LoopTime(picture) : picture.Time + picture.Settled);
                // A stopped View has no background yet, only a start loads it. A paused one draws no captions,
                // but one that is loaded and waits for its clock does.
                var requests = picture.Caption ? new[] { EditorControlMethod.Start }
                    : stopped ? new[] { EditorControlMethod.Start, EditorControlMethod.TimelinePreview }
                    : new[] { EditorControlMethod.TimelinePreview };
                var request = CreateEffectRequest(time);
                sent = await Task.Run(() => SendEffectChart(chart, request, requests));
                stopped = false;
                shown = picture;
            }
            else if (picture.Loop)
            {
                var time = (float)LoopTime(picture);
                sent = await Task.Run(() => sendRequestTimelineSeek(time));
            }
            else break;
            if (sent) continue;
            effectPicture = null;
            EffectPreviewFailed?.Invoke(WebControl.LastError ?? GetLocalizedString("PortClear"));
            return false;
        }
        return true;
    }

    private static double LoopTime(EffectPicture picture)
    {
        const double lead = 1;
        var length = lead + picture.Settled + 2;
        return Math.Max(0, picture.Time - lead + Environment.TickCount64 / 1000d % length);
    }

    private Majson BuildEffectChart(EffectPicture picture)
    {
        var real = SimaiProcess.CaptureChart();
        try
        {
            SimaiProcess.Serialize(picture.Text);
            SimaiProcess.notelist = SimaiProcess.notelist.Where(point =>
                point.time > picture.Time - EffectNotesBefore && point.time < picture.Time + EffectNotesAfter).ToList();
            return BuildSongDetailMajson();
        }
        finally { SimaiProcess.RestoreChart(real); }
    }

    private EditRequestjson CreateEffectRequest(float time)
    {
        var request = CreateNotePreviewRequest(null);
        request.jsonPath = AlphaSession.ChartWorkFile(maidataDir, "effect-preview.json");
        request.startTime = request.previewTimelineTime = time;
        request.deferPlaybackStart = true;
        request.audioSpeed = GetPlaybackSpeed();
        request.backgroundCover = editorSetting!.backgroundCover;
        request.innerBackgroundCover = editorSetting.InnerBackgroundCover;
        request.outerBackgroundCover = editorSetting.OuterBackgroundCover;
        request.showJudgeInfo = editorSetting.ShowJudgeInfo;
        request.showComboInfo = editorSetting.ShowComboInfo;
        request.judgeLineStyle = editorSetting.JudgeLineStyle;
        request.showJudgeText = editorSetting.ShowJudgeText;
        request.comboStatusType = editorSetting.comboStatusType;
        request.showSongDetail = request.showAllPerfect = request.showPausedJudgeAreas = false;
        return request;
    }

    private static bool SendEffectChart(Majson chart, EditRequestjson request, EditorControlMethod[] controls)
    {
        File.WriteAllText(request.jsonPath!, JsonConvert.SerializeObject(chart));
        return controls.All(control =>
        {
            request.control = control;
            return WebControl.RequestPOST(AlphaSession.ViewEndpoint, JsonConvert.SerializeObject(request)) != "ERROR";
        });
    }

    internal async void EndEffectPreview()
    {
        if (effectPicture == null) return;
        effectPicture = null;
        await effectWorker;
        // Something newer, such as playing, has replaced the picture already.
        if (effectPicture != null || effectGeneration != viewControlGeneration || isPlaying) return;
        if (lastEditorState == EditorControlMethod.Stop)
        {
            if (!sendRequestStop()) return;
            lastNotePreviewKey = null;
        }
        else pausedTimelinePreviewActive = false;
        QueueNotePreview(chartChanged: true);
    }

    /// <summary>The preview of the caret must not replace the picture; a moved timeline ends it.</summary>
    private bool KeepsEffectPreview()
    {
        if (!EffectPreviewActive) return false;
        if (Math.Abs(GetTimelinePosition() - effectTimeline) > 0.001) EndEffectPreview();
        return true;
    }
}
