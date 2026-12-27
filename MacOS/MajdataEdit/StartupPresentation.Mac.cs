using System.Globalization;
using System.IO;
using System.Windows;
using Avalonia.Threading;
using MajdataCore;

namespace MajdataEdit;

// The entrance animation after a start from the pet. Both windows stay at their final places, invisible
// but alive, while an overlay moves pictures of them. View does its part in MacStartupPresentation.cs.
// With the preview in this window there is only the first half, which then ends in the final place.
public partial class MainWindow
{
    // Seconds. Whatever goes wrong, both windows are visible when these are over.
    private const double LongestLoad = 10, LongestWaitForView = 5, LongestWaitForPreview = 1.5, LongestHold = 2, LongestHandover = 1, LongestEntrance = 6;
    private const double FadeTime = .1, Lead = .03;

    private readonly Point? startupPresentationOrigin = ReadStartupOrigin();
    private bool startupPresentationStarted;
    private IntPtr hiddenEditor;
    private EntranceOverlay? entrance;
    private double? entranceBegan;
    private Avalonia.Threading.DispatcherTimer? entranceGuard;

    private static Point? ReadStartupOrigin()
    {
        var values = Environment.GetEnvironmentVariable("MAJDATA_STARTUP_ORIGIN")?.Split(';');
        return values is [var left, var top] && double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
               double.TryParse(top, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && double.IsFinite(x) && double.IsFinite(y)
            ? new Point(x, y) : null;
    }

    private void PrepareStartupPresentation()
    {
        PreparePreview();
        if (IsBatchWorker || startupPresentationOrigin == null) return;
        SourceInitialized += (_, _) =>
        {
            hiddenEditor = ((Avalonia.Platform.IMacOSTopLevelPlatformHandle)Native!.TryGetPlatformHandle()!).NSWindow;
            MacEntrance.Hide(hiddenEditor);
            // An alert belongs to a window the user can see, and may stay open for long.
            MessageBox.Opening += EndStartupPresentation;
            // The pet starts View first. Without that View there is nothing to wait for: one that Edit
            // starts later shows itself.
            var paired = AlphaSession.Read(AlphaSession.Current!.Id);
            var opened = MacEntrance.Now;
            double? ready = null;
            entranceGuard = new(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) =>
            {
                if (editorUiReady) ready ??= MacEntrance.Now;
                var limit = entranceBegan + LongestEntrance ?? Math.Min(opened + LongestLoad, ready + LongestWaitForView ?? double.MaxValue);
                if (MacEntrance.Now > limit || entranceBegan == null && !AlphaSession.IsProcess(paired.ViewPid, paired.ViewStart)) EndStartupPresentation();
            });
            entranceGuard.Start();
        };
        Closed += (_, _) =>
        {
            hiddenEditor = IntPtr.Zero;
            RevealStartupEditor();
        };
    }

    private void EndStartupPresentation()
    {
        RevealStartupEditor();
        RestoreStartupView();
    }

    private void RevealStartupEditor()
    {
        entranceGuard?.Stop();
        MessageBox.Opening -= EndStartupPresentation;
        if (hiddenEditor != IntPtr.Zero) MacEntrance.Show(hiddenEditor);
        hiddenEditor = IntPtr.Zero;
        entrance?.Dispose();
        entrance = null;
    }

    private void RestoreStartupView()
    {
        // View quits with its editor and need not appear for that.
        if (!CloseAccepted && startupPresentationOrigin != null && AlphaSession.Current is { } session && Directory.Exists(session.DirectoryPath))
            MacEntrance.Request(session.DirectoryPath, MacEntrance.ShowFile, "");
    }

    private async void FinishStartupPresentation()
    {
        if (startupPresentationStarted)
        {
            // View was started again.
            startupViewAligned = true;
            SendDisplaySettings(background: true);
            QueueNotePreview();
            return;
        }
        startupPresentationStarted = true;
        SendDisplaySettings(background: true);
        var viewDied = false;
        if (hiddenEditor != IntPtr.Zero && startupPresentationOrigin is { } pet && AlphaSession.Current is { } session)
        {
            try { viewDied = !await PlayEntrance(session, pet); }
            catch (Exception error) { Program.WriteCrashLog(error); }
            EndStartupPresentation();
        }
        Exception? failure = null;
        try { await displaySettingsSend.WaitAsync(TimeSpan.FromSeconds(15)); }
        catch (Exception exception) { failure = exception; }
        startupViewAligned = true;
        if (viewDied && IsLoaded)
        {
            CheckAndStartView();
            return;
        }
        QueueNotePreview();
        if (failure != null && IsLoaded)
            MessageBox.Show(this, failure.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    // Returns early when EndStartupPresentation has shown the windows. False if View has died.
    private async Task<bool> PlayEntrance(AlphaSession session, Point pet)
    {
        int viewPid;
        long viewStart;
        using (var process = session.GetProcess(true))
        {
            if (process == null) return false;
            (viewPid, viewStart) = (process.Id, AlphaSession.StartTicks(process));
        }
        bool ViewLives() => AlphaSession.IsProcess(viewPid, viewStart);
        var viewIsHidden = Path.Combine(session.DirectoryPath, MacEntrance.HiddenFile);
        var picturePath = Path.Combine(session.DirectoryPath, MacEntrance.PictureFile);
        if (!previewInside && !File.Exists(viewIsHidden) || Native!.WindowState == WindowState.FullScreen ||
            (Cocoa.SendInteger(hiddenEditor, "isOnActiveSpace") & 1) == 0) return ViewLives();

        TraceStartup("Entrance: begin");
        entranceBegan = MacEntrance.Now;
        await NextFrame();
        await NextFrame();
        if (hiddenEditor == IntPtr.Zero) return true;
        if (previewInside)
        {
            var until = MacEntrance.Now + LongestWaitForPreview;
            while (hiddenEditor != IntPtr.Zero && preview?.IsLive != true && MacEntrance.Now < until && ViewLives()) await Task.Delay(10);
            // View has the display settings when this ends, and shows them a few frames later.
            await Task.WhenAny(displaySettingsSend, Task.Delay(TimeSpan.FromSeconds(Math.Max(0, until - MacEntrance.Now))));
            await Task.Delay(50);
            // The window still shows the notice when the preview says so.
            await Avalonia.Rendering.Composition.ElementComposition.GetElementVisual(preview!)!.Compositor.RequestCompositionBatchCommitAsync().Rendered;
            await NextFrame();
            await NextFrame();
            if (hiddenEditor == IntPtr.Zero) return true;
        }
        var (editor, workArea) = EditorPlace();
        var picture = MacEntrance.Photograph(hiddenEditor, editor.X, editor.Y, editor.Width, editor.Height);
        var centre = previewInside ? editor.Position : EntranceMotion.Centre(editor, workArea);
        var recoil = centre.X - editor.X;
        var area = editor.Union(editor.WithX(editor.X - editor.Height)).Union(new Rect(pet, new Size(1, 1)));
        entrance = new EntranceOverlay(Cocoa.SendInteger(hiddenEditor, "windowNumber"), area);
        EntranceOverlay.Card editorCard = null!;
        // The pictures reach the graphics processor before they have to move.
        EntranceOverlay.Apply(() =>
        {
            editorCard = entrance.Add(picture, false);
            editorCard.Offset(recoil);
            editorCard.Opacity(0);
        });
        await NextFrame();
        if (hiddenEditor == IntPtr.Zero) return true;
        var begin = MacEntrance.Now + Lead;
        EntranceOverlay.Apply(() =>
        {
            editorCard.Opacity(1);
            editorCard.GrowFrom(pet - new Rect(centre, editor.Size).Center, EntranceMotion.StartScale, EntranceMotion.Smoothstep, begin, EntranceMotion.Arrival);
        });
        // In the rest between the two phases nobody sees the frames this costs.
        if (!previewInside) MacEntrance.Request(session.DirectoryPath, MacEntrance.CaptureFile, MacEntrance.CaptureRequest(begin + EntranceMotion.Arrival));
        TraceStartup("Entrance: Edit from pet");

        // View applies its settings meanwhile. If that takes longer, the editor rests in the centre until then.
        var arrived = begin + (previewInside ? EntranceMotion.Arrival : EntranceMotion.ArrivalPhase);
        MacWindowPicture? viewPicture = null;
        EntranceOverlay.Card? viewCard = null;
        while (!previewInside && hiddenEditor != IntPtr.Zero && viewPicture == null && MacEntrance.Now < arrived + LongestHold && ViewLives())
            if (File.Exists(picturePath)) viewPicture = await Task.Run(() => MacWindowPicture.Read(picturePath));
            else await Task.Delay(10);
        if (hiddenEditor == IntPtr.Zero) return true;
        BringViewAlong();
        if (viewPicture != null)
        {
            EntranceOverlay.Apply(() =>
            {
                viewCard = entrance!.Add(viewPicture, true);
                viewCard.Opacity(0);
            });
            await NextFrame();
            if (hiddenEditor == IntPtr.Zero) return true;
        }

        var release = Math.Max(arrived, MacEntrance.Now + Lead);
        var settled = previewInside ? arrived : release + EntranceMotion.ReleasePhase;
        if (!previewInside) EntranceOverlay.Apply(() =>
        {
            editorCard.Slide(recoil, recoil, EntranceMotion.Squeeze, EntranceMotion.Spring, release);
            if (viewCard == null) return;
            var view = new Rect(viewPicture!.X, viewPicture.Y, viewPicture.Width, viewPicture.Height);
            var way = centre.X - view.X;
            viewCard.Slide(way, way * (1 - EntranceMotion.Squeezed(view, centre.X)), EntranceMotion.Squeeze, EntranceMotion.Spring, release);
            viewCard.FadeIn(release, EntranceMotion.ReleasePhase * EntranceMotion.ViewAppears);
            viewCard.FadeShadow(settled, FadeTime);
        });
        // View's window appears on time even if the editor is busy at that moment.
        if (viewCard != null) MacEntrance.Request(session.DirectoryPath, MacEntrance.ShowFile, MacEntrance.ShowRequest(settled, FadeTime));
        TraceStartup("Entrance: View from Edit");
        while (hiddenEditor != IntPtr.Zero && MacEntrance.Now < settled) await Task.Delay(TimeSpan.FromSeconds(Math.Max(.001, settled - MacEntrance.Now)));
        while (hiddenEditor != IntPtr.Zero && viewCard != null && File.Exists(viewIsHidden) && MacEntrance.Now < settled + FadeTime + LongestHandover && ViewLives())
            await Task.Delay(5);
        if (hiddenEditor == IntPtr.Zero) return true;
        TraceStartup("Entrance: View handed over");
        // The editor's shadow falls on View, so it changes last and over the real window.
        if (viewCard != null) EntranceOverlay.Apply(viewCard.Remove);
        var fade = MacEntrance.Now;
        for (var shown = 0d; shown < 1;)
        {
            await NextFrame();
            if (hiddenEditor == IntPtr.Zero) return true;
            shown = Math.Min(1, (MacEntrance.Now - fade) / FadeTime);
            EntranceOverlay.Apply(() =>
            {
                MacEntrance.SetAlpha(hiddenEditor, shown);
                editorCard.ShadowOpacity(1 - EntranceMotion.ShadowFade.At(shown));
            });
        }
        await NextFrame();
        await NextFrame();
        TraceStartup("Entrance: complete");
        return ViewLives();
    }

    private (Rect Frame, Rect WorkArea) EditorPlace()
    {
        using var pool = new Cocoa.Pool();
        var height = SystemParameters.PrimaryScreenHeight;
        Rect FromTop(Cocoa.NativeRect area) => new(area.X, height - area.Y - area.Height, area.Width, area.Height);
        return (FromTop(Cocoa.SendRect(hiddenEditor, "frame")),
            FromTop(Cocoa.SendRect(Cocoa.Send(hiddenEditor, "screen"), "visibleFrame")));
    }

    private static Task NextFrame()
    {
        var frame = new TaskCompletionSource();
        FrameClock.Request(frame.SetResult);
        return frame.Task;
    }
}
