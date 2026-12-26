using System.Windows.Input;

namespace MajdataEdit;

// Settings keep the Windows gesture strings; people see the symbols of their own keyboard.
internal static class MacShortcuts
{
    internal static string Display(string gesture)
    {
        var parts = gesture.Split('+');
        var modifiers = parts[..^1].Select(part => part.Trim().ToUpperInvariant()).ToArray();
        // The order of macOS menus.
        return (modifiers.Any(part => part is "WIN" or "WINDOWS") ? "⌃" : "") + (modifiers.Contains("ALT") ? "⌥" : "") +
            (modifiers.Contains("SHIFT") ? "⇧" : "") + (modifiers.Any(part => part is "CTRL" or "CONTROL") ? "⌘" : "") + KeyName(parts[^1].Trim());
    }

    private static string KeyName(string key) => key.ToUpperInvariant() switch
    {
        "RETURN" or "ENTER" => "↩", "BACK" or "BACKSPACE" => "⌫", "DELETE" or "DEL" => "⌦", "ESCAPE" or "ESC" => "⎋", "TAB" => "⇥",
        "UP" => "↑", "DOWN" => "↓", "LEFT" => "←", "RIGHT" => "→", "HOME" => "↖", "END" => "↘", "PAGEUP" => "⇞", "PAGEDOWN" => "⇟",
        "SPACE" => "空格", "WHEEL" => "滚轮",
        "OEMSEMICOLON" => ";", "OEMQUOTES" => "'", "OEMCOMMA" => ",", "OEMPERIOD" => ".", "OEMQUESTION" => "/", "OEMPIPE" => "\\",
        "OEMOPENBRACKETS" => "[", "OEMCLOSEBRACKETS" => "]", "OEMMINUS" => "-", "OEMPLUS" => "=", "OEMTILDE" => "`",
        var letter when letter.Length == 1 => letter,
        _ => key
    };

    // Quit, hide and switching between apps and input sources never reach the editor, with or
    // without further modifiers. The others are taken by the window and settings commands.
    internal static bool IsReserved(Key key, ModifierKeys modifiers) => modifiers.HasFlag(ModifierKeys.Control) &&
        (key is Key.Q or Key.H or Key.Tab or Key.Space || modifiers == ModifierKeys.Control && key is Key.W or Key.M or Key.OemComma);
}
