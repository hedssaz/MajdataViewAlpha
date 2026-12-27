namespace MajdataEdit;

// What the autosave module needs from the editor.
internal static class MainWindow { internal static string maidataDir = ""; }
internal static class SimaiProcess { internal static string Text = ""; internal static string ExportText() => Text; internal static bool TryReadOffset(string text, out float offset) => float.TryParse(text, out offset); }
