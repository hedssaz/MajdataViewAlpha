using Avalonia.LogicalTree;
using WPFLocalizeExtension.Engine;

namespace MajdataEdit;

public partial class EditorSettingPanel
{
    // Chosen over the generated InitializeComponent(bool) by the original constructor.
    private void InitializeComponent()
    {
        InitializeComponent(true);
        Title = LocalizeDictionary.Instance["EditorSetting"];
        Loaded += Window_Loaded;
        Closing += Window_Closing;
        foreach (var speed in new[] { ViewerSpeed, ViewerTouchSpeed, StarSpeed })
            speed.LostFocus += (sender, e) => SpeedTextBox_LostKeyboardFocus(sender!, e);
        EditorFontSize.LostFocus += (sender, e) => FontSizeTextBox_LostKeyboardFocus(sender!, e);
        foreach (var combo in SettingsFields.GetLogicalDescendants().OfType<ComboBox>())
            combo.PreviewMouseWheel += ComboBox_PreviewMouseWheel;
    }
}
