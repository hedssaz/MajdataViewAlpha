using Avalonia.LogicalTree;

namespace MajdataEdit;

public partial class MainWindow
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        this.PreviewKeyDown += SidebarKeyDown;
        this.PreviewKeyDown += ShortcutBeforeControl;
        KeyDown += (_, e) => RunShortcut(e, e.Key);
        // Keys pressed in a context menu do not pass through the window.
        FumenContextMenu.KeyDown += (_, e) => RunShortcut(e, e.Key);
        Closing += Window_Closing;
        Loaded += Window_Loaded;
        // Preview, waveform and tools are not inside EditorRoot.
        DragDrop.SetAllowDrop(this, true);
        this.DragEnter += Grid_DragEnter;
        this.Drop += Grid_Drop;
        // The text area answers that it takes only text, and macOS then does not deliver the files at all.
        AddHandler(DragDrop.DragOverEvent, (_, e) => { if (e.DataTransfer.Contains(DataFormat.File)) e.DragEffects = DragDropEffects.Copy; }, handledEventsToo: true);
        SyntaxErrorRow.MouseLeftButtonUp += SyntaxDiagnostics_Click;
        StaticMuriRow.MouseLeftButtonUp += StaticDiagnostics_Click;
        DynamicMuriRow.MouseLeftButtonUp += DynamicDiagnostics_Click;
        MusicWave.MouseWheel += MusicWave_MouseWheel;
        MusicWave.PreviewMouseLeftButtonDown += MusicWave_PreviewMouseLeftButtonDown;
        MusicWave.PreviewMouseLeftButtonUp += MusicWave_PreviewMouseLeftButtonUp;
        MusicWave.PreviewMouseRightButtonDown += MusicWave_PreviewMouseRightButtonDown;
        MusicWave.MouseMove += MusicWave_MouseMove;
        MusicWave.LostMouseCapture += (sender, _) => MusicWave_LostMouseCapture(sender!, null!);
        ToolsMenu.SubmenuOpened += ToolsMenu_Opened;
        MediaTimelinePanel.CloseRequested += MediaTimelinePanel_CloseRequested;
        FumenContent.PreviewKeyDown += FumenContent_OnPreviewKeyDown;
        AttachPinch();
        FumenContextMenu.Opened += FumenContextMenu_Opened;
        OffsetTextBox.MouseWheel += OffsetTextBox_MouseWheel;
        foreach (var label in new[] { ViewerTouchSpeedCaption, ViewerTouchSpeed, ViewerSpeedCaption, ViewerSpeed })
            label.MouseUp += SettingLabel_MouseUp;
        
        // RefreshShortcutBindings looks these up by name in FumenContent.Resources.
        void Command(string name, Action execute) => FumenContent.Resources[name] = new EditorCommand(execute);
        Command("PlayAndPause", () => PlayAndPause_Executed(FumenContent, null!));
        Command("SaveFile", () => SaveFile_Command_Executed(FumenContent, null!));
        Command("StopPlaying", () => StopPlaying_Executed(FumenContent, null!));
        Command("SendToView", () => SendToView_Executed(FumenContent, null!));
        Command("IncreasePlaybackSpeed", () => IncreasePlaybackSpeed_Executed(FumenContent, null!));
        Command("DecreasePlaybackSpeed", () => DecreasePlaybackSpeed_Executed(FumenContent, null!));
        Command("Find", () => FindCommand_Executed(FumenContent, null!));
        Command("MirrorLR", () => MirrorLRCommand_Executed(FumenContent, null!));
        Command("MirrorUD", () => MirrorUDCommand_Executed(FumenContent, null!));
        Command("Mirror180", () => Mirror180Command_Executed(FumenContent, null!));
        Command("Mirror45", () => Mirror45Command_Executed(FumenContent, null!));
        Command("MirrorCcw45", () => MirrorCcw45Command_Executed(FumenContent, null!));
    }

    private static readonly string[] selectionCommands = ["MirrorLR", "MirrorUD", "Mirror180", "Mirror45", "MirrorCcw45"];

    // The text has these bindings itself. Everywhere else in the window they work as menu shortcuts do on macOS.
    private void RunShortcut(KeyEventArgs e, Key key)
    {
        if (e.Handled || customShortcutBindings.FirstOrDefault(item => item.Gesture.Key == key && item.Gesture.KeyModifiers == e.KeyModifiers) is not { } binding ||
            e.Source is TextBox && selectionCommands.Any(name => ReferenceEquals(FumenContent.Resources[name], binding.Command))) return;
        e.Handled = true;
        (e.Source as ILogical)?.FindLogicalAncestorOfType<MenuBase>(true)?.Close();
        if (e.Key == Key.ImeProcessed && e.Source is TextArea area) Editor.PreeditText.Commit(area);
        binding.Command.Execute(null);
    }

    private void ShortcutBeforeControl(object sender, KeyEventArgs e)
    {
        // An input method that is composing gets every key, but has no use for Command.
        if (e.Key == Key.ImeProcessed)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Meta)) RunShortcut(e, e.PhysicalKey.ToQwertyKey());
        }
        // Avalonia's buttons and lists react to these two whatever the modifiers are.
        else if (e.Key is Key.Return or Key.Space && e.Source is Button or ComboBox)
        {
            RunShortcut(e, e.Key);
            if ((e.KeyModifiers & ~KeyModifiers.Shift) != 0) e.Handled = true;
        }
    }

    private sealed class EditorCommand(Action execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}
