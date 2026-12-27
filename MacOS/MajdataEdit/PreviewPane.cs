using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using MajdataCore;
using MajdataMac;
using Size = Avalonia.Size;

namespace MajdataEdit;

// Where the preview is: in the middle of this window, or in View's own. View decides that once, at its start, so moving
// the preview starts it again. A full screen is a visit of View's own window that ends in the place it came from.
public partial class MainWindow
{
    private const double TextMinWidth = 240, PreviewMinWidth = 220, DividerWidth = 5, MenuHeight = 24, ToolsMinWidth = 280;
    // Room for about 45 characters beside the line numbers; the text gets this before the preview may fill its height.
    private const int TextColumns = 45;
    private const int RestartsAtOnce = 2;
    private static readonly TimeSpan RestartPeriod = TimeSpan.FromMinutes(1);
    private static readonly Size ownWindowMinimum = new(584, 478), oneWindowMinimum = new(960, 540);

    private bool previewInside, previewFullScreen, previewMoving;
    private EmbeddedPreview? preview;
    private Grid? previewRow, previewPane;
    private StackPanel? previewNotice;
    private TextBlock? previewNoticeText;
    private Button? previewNoticeButton;
    private Size? oneWindowSize;
    private readonly Queue<DateTime> previewRestarts = new();
    private Avalonia.Threading.DispatcherTimer? previewWatch;

    #region Placement

    internal bool PreviewIsInside => previewInside;

    private static bool HasPreviewPane => !IsBatchWorker && AlphaSession.Current != null;

    // Before View starts and before the window has its size.
    private void PreparePreview()
    {
        if (!HasPreviewPane) return;
        var session = AlphaSession.Current!;
        previewInside = Program.StoredSettings()?[nameof(EditorSetting.PreviewInOwnWindow)] is not Newtonsoft.Json.Linq.JValue { Value: true };
        // The pet has already started View, and may have read other settings.
        using (var started = session.GetProcess(true))
            if (started != null) previewInside = PreviewLink.IsEmbedded(session);
            else PreviewLink.Prepare(session, previewInside);
        LimitWindow();
        if (previewInside)
        {
            sidebarRatio = OneWindowToolsRatio;
            (Width, Height) = DefaultOneWindowSize(SystemParameters.WorkArea);
        }
        Closed += (_, _) => previewWatch?.Stop();
    }

    private const double OneWindowToolsRatio = .28, TwoWindowToolsRatio = .425;

    private void LimitWindow()
    {
        var smallest = previewInside ? oneWindowMinimum : ownWindowMinimum;
        (MinWidth, MinHeight) = (smallest.Width, smallest.Height);
        editorMinimumWidth = previewInside ? TextMinWidth + DividerWidth + PreviewMinWidth : 260;
        if (editorColumn is { MinWidth: > 0 }) editorColumn.MinWidth = editorMinimumWidth;
    }

    private static Size DefaultOneWindowSize(Rect area) => new(
        Math.Clamp(area.Width * .95, oneWindowMinimum.Width, 1440), Math.Clamp(area.Height * .92, oneWindowMinimum.Height, 880));

    // Between the text and the tools, above the footer and the waveform.
    private void PlacePreviewPane(Grid host, Grid editor)
    {
        if (!HasPreviewPane) return;
        host.Children.Remove(editor);
        previewNoticeText = new TextBlock { Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        previewNoticeButton = new Button { Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(12, 5), HorizontalAlignment = HorizontalAlignment.Center };
        previewNoticeButton.Click += (_, _) => PreviewNoticeButton();
        previewNotice = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16) };
        previewNotice.Children.AddRange([previewNoticeText, previewNoticeButton]);
        // The menu lies over the top of this row.
        previewPane = new Grid { Margin = new Thickness(0, MenuHeight, 0, 0), Background = Brushes.Black };
        previewPane.Children.Add(previewNotice);
        var divider = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent, Focusable = false };
        divider.SetResourceReference(Control.TemplateProperty, "TransparentGridSplitter");
        // A plain click ends with this event, too.
        divider.DragCompleted += (_, e) => { if (e.Vector.X != 0) RememberDivider(); };
        divider.DoubleTapped += (_, _) => { SetPreviewShare(0); SizePreview(); SaveEditorSetting(); };
        previewRow = new Grid { ColumnDefinitions = new("*,0,0") };
        Grid.SetColumn(divider, 1);
        Grid.SetColumn(previewPane, 2);
        previewRow.Children.AddRange([editor, divider, previewPane]);
        host.Children.Add(previewRow);
        previewRow.SizeChanged += (_, _) => SizePreview();
        // The text gets its size from the settings, which are read later.
        FumenContent.PropertyChanged += (_, e) => { if (e.Property == FontSizeProperty || e.Property == FontFamilyProperty) SizePreview(); };
        ShowPreviewPane();
        ShowPreviewNotice("PreviewStarting");
        previewWatch = new(TimeSpan.FromMilliseconds(500), Avalonia.Threading.DispatcherPriority.Background, (_, _) => WatchPreview());
        previewWatch.Start();
    }

    private void ShowPreviewPane()
    {
        if (previewRow == null) return;
        if (previewInside && preview == null)
        {
            preview = new EmbeddedPreview(AlphaSession.Current!);
            preview.LiveChanged += live => previewNotice!.IsVisible = !live;
            preview.IsLoading = () => !EffectPreviewActive && pendingNotePreviewSend is { IsCompleted: false };
            preview.FullScreenAsked += () => MovePreview(false, true);
            preview.AddHandler(InputElement.PointerPressedEvent, (_, _) =>
            {
                // The note is written into the text.
                Editor.PreeditText.Commit(FumenContent.TextArea);
                SayPauseFirst();
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            previewPane!.Children.Insert(0, preview);
        }
        var shown = previewInside || previewFullScreen;
        previewPane!.IsVisible = shown;
        previewRow.ColumnDefinitions[0].MinWidth = shown ? TextMinWidth : 0;
        previewRow.ColumnDefinitions[1].Width = new GridLength(shown ? DividerWidth : 0);
        previewRow.ColumnDefinitions[2].MinWidth = shown ? PreviewMinWidth : 0;
        SizePreview();
        Localize(Menu_PreviewPlace, HeaderedSelectingItemsControl.HeaderProperty, previewInside ? "PopOutPreview" : "PopInPreview");
        Menu_RemapViewer.IsVisible = Menu_RemapViewerSeparator.IsVisible = !previewInside;
    }

    private int saidPauseFirst = -1;
    // Once for each playback. View does not even report such a click.
    private void SayPauseFirst()
    {
        if (!isPlaying || saidPauseFirst == viewControlGeneration || editorSetting?.EnableVisualChartEditor != true) return;
        saidPauseFirst = viewControlGeneration;
        PetStatusClient.Notify("waiting", "Pause to write notes");
    }

    #endregion

    #region Divider

    // Zero stands for a preview as wide as it is high, as long as that leaves the text enough room.
    private void SetPreviewShare(float share)
    {
        if (toolSidebarColumn?.ActualWidth > 0) editorSetting!.PreviewShareWithTools = share;
        else editorSetting!.PreviewShare = share;
    }

    private void RememberDivider()
    {
        var total = previewRow!.Bounds.Width - DividerWidth;
        if (total <= 0) return;
        SetPreviewShare((float)(previewRow.ColumnDefinitions[2].ActualWidth / total));
        SaveEditorSetting();
    }

    private void SizePreview()
    {
        if (previewRow == null) return;
        var column = previewRow.ColumnDefinitions[2];
        var total = previewRow.Bounds.Width - DividerWidth;
        if (!previewPane!.IsVisible || total <= 0)
        {
            if (!previewPane.IsVisible) column.Width = new GridLength(0);
            return;
        }
        double Wanted(float share)
        {
            var width = share > 0 ? share * total : Math.Min(previewRow.Bounds.Height - MenuHeight, total - ComfortableTextWidth);
            return Math.Clamp(width, PreviewMinWidth, Math.Max(PreviewMinWidth, total - TextMinWidth));
        }
        var closed = Wanted(editorSetting?.PreviewShare ?? 0);
        // While the tools slide in or out the divider moves from one of its places to the other.
        var tools = toolSidebarColumn?.ActualWidth ?? 0;
        var opened = Math.Max(ToolsMinWidth, (tools + editorColumn?.ActualWidth ?? 0) * sidebarRatio);
        var width = tools <= 0 ? closed : closed + (Wanted(editorSetting?.PreviewShareWithTools ?? 0) - closed) * Math.Min(1, tools / opened);
        column.Width = new GridLength(Math.Round(width));
    }

    private double ComfortableTextWidth
    {
        get
        {
            var view = FumenContent.TextArea.TextView;
            var scrollBar = 14;
            return TextColumns * view.WideSpaceWidth + FumenContent.TextArea.LeftMargins.Sum(margin => margin.Bounds.Width) + scrollBar;
        }
    }

    #endregion

    #region Moving

    // An export or a playback queue holds on to the View it has started with.
    private bool PreviewIsBusy => !editorUiReady || hiddenEditor != IntPtr.Zero || renderingOffline || multiPreparing || multiRecording ||
        chartQueueStop != null || activeChartExport != null || recordVideoWindow?.IsRecording == true || gifExportWindow?.IsRecording == true;

    private void PreviewPlace_Click(object? sender, RoutedEventArgs e)
    {
        if (previewFullScreen)
        {
            MovePreview(true);
            return;
        }
        editorSetting!.PreviewInOwnWindow = previewInside;
        SaveEditorSetting();
        // An open page would write its own choice back.
        if (toolTabs.TryGetValue(typeof(EditSettingsPanel), out var page)) ((EditSettingsPanel)page.Window).PreviewPlace.SelectedIndex = previewInside ? 1 : 0;
        WatchPreview();
    }

    // Brings the preview to where the settings want it, and View back to life.
    private void WatchPreview()
    {
        if (previewMoving || CloseAccepted || WebControl.IsShuttingDown || editorSetting == null || PreviewIsBusy) return;
        var session = AlphaSession.Current!;
        using var view = session.GetProcess(true);
        if (previewFullScreen)
        {
            if (view != null && !File.Exists(Path.Combine(session.DirectoryPath, PreviewLink.ReturnFile))) return;
            Native?.Activate();
            MovePreview(true);
        }
        else if (editorSetting.PreviewInOwnWindow == previewInside) MovePreview(!editorSetting.PreviewInOwnWindow);
        else if (view != null)
        {
            if (previewStopped) ShowPreviewNotice("PreviewStarting");
            previewStopped = false;
        }
        // Its own window may be closed on purpose, but not while it is still opening.
        else if ((previewInside || !startupViewAligned) && !previewStopped) RestartPreview();
    }

    private async void MovePreview(bool inside, bool fullScreen = false)
    {
        if (previewMoving || PreviewIsBusy) return;
        previewMoving = true;
        try
        {
            var session = AlphaSession.Current!;
            if (selectedDifficulty >= 0)
            {
                var position = GetTimelinePosition();
                if (isPlaying) ToggleStop();
                SetTimelinePosition(position);
            }
            CancelNotePreview();
            ShowPreviewNotice(fullScreen ? "PreviewFullScreen" : "PreviewStarting", fullScreen ? "PopInPreview" : null);
            await CloseView(session);
            if (CloseAccepted || !IsLoaded) return;
            // Somebody may have pressed play meanwhile.
            if (isPlaying) ToggleStop();
            lastEditorState = EditorControlMethod.Stop;
            var wasInWindow = previewInside || previewFullScreen;
            (previewInside, previewFullScreen, previewStopped) = (inside, fullScreen, false);
            PreviewLink.Prepare(session, inside, fullScreen);
            var pane = previewPane!.Bounds.Width + DividerWidth;
            if (wasInWindow != (inside || fullScreen)) FitWindow(pane);
            ShowPreviewPane();
            CheckAndStartView();
        }
        finally { previewMoving = false; }
    }

    private static async Task CloseView(AlphaSession session)
    {
        using var view = session.GetProcess(true);
        if (view == null) return;
        ViewApp.Close(session);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await view.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            view.Kill();
            await view.WaitForExitAsync();
        }
    }

    // The text keeps its width: the window gives up the preview's part on the left, where View's window goes, or takes it back.
    private void FitWindow(double pane)
    {
        LimitWindow();
        if (sidebarRatio is OneWindowToolsRatio or TwoWindowToolsRatio) sidebarRatio = previewInside ? OneWindowToolsRatio : TwoWindowToolsRatio;
        if (Native?.WindowState != WindowState.Normal) return;
        var area = Native.Screens.ScreenFromWindow(Native)?.WorkingArea.ToRect(1) ?? SystemParameters.WorkArea;
        var right = Left + Width;
        if (previewInside)
        {
            var size = (oneWindowSize ?? DefaultOneWindowSize(area)).Constrain(area.Size);
            (Width, Height) = (size.Width, size.Height);
            Left = Math.Clamp(right - size.Width, area.X, area.Right - size.Width);
            Top = Math.Clamp(Top, area.Y, area.Bottom - size.Height);
        }
        else
        {
            oneWindowSize = new Size(Width, Height);
            var width = Math.Max(MinWidth, Width - pane);
            Width = width;
            Left = right - width;
        }
    }

    #endregion

    #region Notice

    // Set once View has died too often. It then waits for the button, or for the next playback.
    private bool previewStopped;

    private void RestartPreview()
    {
        if (isPlaying) TogglePause();
        // The new View has nothing to continue.
        lastEditorState = EditorControlMethod.Stop;
        while (previewRestarts.TryPeek(out var first) && DateTime.UtcNow - first > RestartPeriod) previewRestarts.Dequeue();
        previewStopped = previewRestarts.Count >= RestartsAtOnce;
        if (previewStopped)
        {
            // The pane says so already.
            viewAlignmentTimer?.Stop();
            ShowPreviewNotice("PreviewStopped", "PreviewRestart");
            return;
        }
        previewRestarts.Enqueue(DateTime.UtcNow);
        ShowPreviewNotice("PreviewRestarting");
        CheckAndStartView();
    }

    private void PreviewNoticeButton()
    {
        // The button is about to disappear.
        FumenContent.Focus();
        if (previewFullScreen)
        {
            MovePreview(true);
            return;
        }
        previewStopped = false;
        previewRestarts.Clear();
        ShowPreviewNotice("PreviewStarting");
        CheckAndStartView();
    }

    // The pane shows that View is gone or on its way, and that needs no alert. Its own window needs one unless it is just opening.
    private bool PreviewSaysSo => previewInside || previewFullScreen || previewMoving || AlphaSession.Current is { } session && !ViewApp.IsReady(session);

    private void ShowPreviewNotice(string text, string? button = null)
    {
        if (previewNotice == null) return;
        previewNotice.IsVisible = preview?.IsLive != true || previewFullScreen;
        Localize(previewNoticeText!, TextBlock.TextProperty, text);
        previewNoticeButton!.IsVisible = button != null;
        if (button != null) Localize(previewNoticeButton, ContentControl.ContentProperty, button);
    }

    // The language can change while the text is shown; at the start it always does.
    private static void Localize(Avalonia.Controls.Control target, Avalonia.AvaloniaProperty property, string key) =>
        target.Bind(property, new Avalonia.Data.Binding($"[{key}]") { Source = WPFLocalizeExtension.Engine.LocalizeDictionary.Instance });

    #endregion
}
