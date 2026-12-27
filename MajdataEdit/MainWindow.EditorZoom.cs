using System.Windows;
using System.Windows.Input;

namespace MajdataEdit;

public partial class MainWindow
{
    internal void SetEditorFontSize(double size)
    {
        fumenEditor.SetFontSize(size);
        SaveEditorFontSize();
    }

    private void SaveEditorFontSize()
    {
        if (editorSetting.FontSize == (float)FumenContent.FontSize) return;
        editorSetting.FontSize = (float)FumenContent.FontSize;
        SaveEditorSetting();
        // An open page would write its own value back.
        if (toolTabs.TryGetValue(typeof(EditSettingsPanel), out var page)) ((EditSettingsPanel)page.Window).ShowFontSize();
    }

    private void ZoomEditor(int points) =>
        SetEditorFontSize(points == 0 ? new EditorSetting().FontSize : Math.Round(FumenContent.FontSize) + points);

    private void EditorZoomIn_Click(object sender, RoutedEventArgs e) => ZoomEditor(1);
    private void EditorZoomOut_Click(object sender, RoutedEventArgs e) => ZoomEditor(-1);
    private void EditorZoomReset_Click(object sender, RoutedEventArgs e) => ZoomEditor(0);

    private bool ZoomWithKey(KeyEventArgs e)
    {
        int? points = IsZoomKey(e, editorSetting.EditorZoomInKey) ? 1
            : IsZoomKey(e, editorSetting.EditorZoomOutKey) ? -1
            : IsZoomKey(e, editorSetting.EditorZoomResetKey) ? 0 : null;
        if (points is { } step) ZoomEditor(step);
        return points != null;
    }

    // The keypad counts like the main keys, and the plus sign may need Shift.
    private static bool IsZoomKey(KeyEventArgs e, string gesture) =>
        ShortcutMatches(e, gesture) || (Keyboard.Modifiers & ~ModifierKeys.Shift) == ModifierKeys.Control && e.Key switch
        {
            Key.Add or Key.OemPlus => "Ctrl+OemPlus",
            Key.Subtract => "Ctrl+OemMinus",
            Key.NumPad0 => "Ctrl+0",
            _ => null
        } is { } plain && plain.Equals(gesture, StringComparison.OrdinalIgnoreCase);
}
