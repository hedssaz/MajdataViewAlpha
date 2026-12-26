using System.Windows.Input;

namespace MajdataEdit.Editor;

// Editing keys that AvaloniaEdit leaves on Control or lacks on macOS.
internal static class EditorKeys
{
    internal static void Attach(TextArea area)
    {
        void Add(ICommand command, Key key, KeyModifiers modifiers) => area.DefaultInputHandler.KeyBindings.Add(
            new KeyBinding { Command = command, Gesture = new Avalonia.Input.KeyGesture(key, modifiers) });
        Add(ApplicationCommands.Redo, Key.Z, KeyModifiers.Meta | KeyModifiers.Shift);
        Add(EditingCommands.DeletePreviousWord, Key.Back, KeyModifiers.Alt);
        Add(EditingCommands.DeleteNextWord, Key.Delete, KeyModifiers.Alt);
        Add(AvaloniaEditCommands.DeleteLine, Key.D, KeyModifiers.Meta);
        Add(AvaloniaEditCommands.IndentSelection, Key.I, KeyModifiers.Meta);
        area.KeyDown += (_, e) =>
        {
            if (e.Handled || e.Key != Key.Back || e.KeyModifiers != KeyModifiers.Meta) return;
            if (area.Selection.IsEmpty) EditingCommands.SelectToLineStart.Execute(null, area);
            EditingCommands.Backspace.Execute(null, area);
            e.Handled = true;
        };
    }
}
