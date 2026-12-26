namespace MajdataEdit;

public partial class MainWindow
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        this.PreviewKeyDown += SidebarKeyDown;
        Closing += Window_Closing;
        Loaded += Window_Loaded;
        EditorRoot.DragEnter += Grid_DragEnter;
        EditorRoot.Drop += Grid_Drop;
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

    private sealed class EditorCommand(Action execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}
