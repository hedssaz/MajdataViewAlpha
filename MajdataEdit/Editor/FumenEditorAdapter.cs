using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using System.Windows.Input;

namespace MajdataEdit.Editor;

internal readonly record struct EditorSelection(int Start, int Length);

internal sealed class FumenEditorAdapter
{
    private readonly TextEditor editor;
    private ITextSourceVersion? textVersion;
    private string rawText = "", normalizedText = "";
    private bool hasCrLf;

    public FumenEditorAdapter(TextEditor editor)
    {
        this.editor = editor;
        editor.Options.AllowScrollBelowDocument = true;
        // AvalonEdit normally maps a click below the document to the last line's
        // mouse column. Correct the drag anchor after its selection handler runs.
        editor.TextArea.AddHandler(Mouse.MouseDownEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left && Keyboard.Modifiers == ModifierKeys.None &&
                Mouse.Captured == editor.TextArea)
                MoveCaretBelowDocument(e.GetPosition(editor.TextArea.TextView).Y);
        }), true);
#if MACOS
        PreeditText.Attach(editor);
        EditorKeys.Attach(editor.TextArea);
#endif
    }

    internal bool MoveCaretBelowDocument(double viewY)
    {
        var view = editor.TextArea.TextView;
        if (viewY < 0 || viewY >= view.ActualHeight || viewY + view.ScrollOffset.Y < view.DocumentHeight)
            return false;
        editor.TextArea.ClearSelection();
        editor.CaretOffset = editor.Document.TextLength;
        return true;
    }

    internal const float SmallestFontSize = 8, LargestFontSize = 40;

    // Keeps the caret's line where it is, or the first visible one when the caret is out of sight.
    internal void SetFontSize(double size)
    {
        size = Math.Clamp(size, SmallestFontSize, LargestFontSize);
        if (size == editor.FontSize) return;
        var view = editor.TextArea.TextView;
        var line = editor.TextArea.Caret.Line;
        var place = view.GetVisualTopByDocumentLine(line) - view.ScrollOffset.Y;
        if (place < 0 || place >= view.ActualHeight)
        {
            line = view.GetDocumentLineByVisualTop(view.ScrollOffset.Y).LineNumber;
            place = view.GetVisualTopByDocumentLine(line) - view.ScrollOffset.Y;
        }
        editor.FontSize = size;
        editor.UpdateLayout();
        editor.ScrollToVerticalOffset(Math.Max(0, view.GetVisualTopByDocumentLine(line) - place));
    }

    internal bool ZoomWithWheel(int delta, ModifierKeys modifiers, string gesture = "Ctrl+Wheel")
    {
        if (!MainWindow.WheelShortcutMatches(modifiers, gesture) || delta == 0)
            return false;
        SetFontSize(editor.FontSize + delta / 120d);
        return true;
    }

    public string Text
    {
        get { RefreshText(); return normalizedText; }
        set => editor.Text = value ?? string.Empty;
    }

    public int CaretOffset
    {
        get => RawToNormalizedOffset(editor.CaretOffset);
        set => editor.CaretOffset = NormalizedToRawOffset(value);
    }

    public int CurrentLine => editor.Document.GetLineByOffset(editor.CaretOffset).LineNumber;
    public int CurrentColumn
    {
        get
        {
            var line = editor.Document.GetLineByOffset(editor.CaretOffset);
            return editor.CaretOffset - line.Offset;
        }
    }
    public string SelectedText => editor.SelectedText;
    public bool HasSelection => editor.SelectionLength > 0;
    public EditorSelection Selection
    {
        get
        {
            var start = RawToNormalizedOffset(editor.SelectionStart);
            var end = RawToNormalizedOffset(editor.SelectionStart + editor.SelectionLength);
            return new EditorSelection(start, end - start);
        }
    }

    public void Focus() => editor.Focus();

    public bool Undo()
    {
        if (!editor.Document.UndoStack.CanUndo)
            return false;

        editor.Document.UndoStack.Undo();
        return true;
    }

    public void ReplaceSelection(string text)
    {
        var start = editor.SelectionStart;
        editor.Document.Replace(start, editor.SelectionLength, text ?? string.Empty);
        editor.Select(start, text?.Length ?? 0);
    }

    // Undoing ReplaceSelection leaves the old text selected, and the next key would replace it. This leaves a caret.
    public void Replace(int start, int length, string text)
    {
        Select(start + length, 0);
        var rawStart = NormalizedToRawOffset(start);
        editor.Document.Replace(rawStart, editor.CaretOffset - rawStart, text);
        Select(start + text.Length, 0);
    }

    public void ReplaceAll(string text)
    {
        editor.Document.Replace(0, editor.Document.TextLength, text ?? string.Empty);
        editor.CaretOffset = 0;
        editor.ScrollToHome();
    }

    public void Select(int start, int length)
    {
        var normalizedLength = Text.Length;
        start = Math.Clamp(start, 0, normalizedLength);
        length = Math.Clamp(length, 0, normalizedLength - start);
        var rawStart = NormalizedToRawOffset(start);
        var rawEnd = NormalizedToRawOffset(start + length);
        editor.Select(rawStart, rawEnd - rawStart);
        editor.CaretOffset = rawEnd;
        var caretLine = editor.Document.GetLineByOffset(rawEnd);
        var caretColumn = rawEnd - caretLine.Offset + 1;
        editor.ScrollTo(caretLine.LineNumber, caretColumn);
        editor.TextArea.Caret.BringCaretToView();
    }

    public void SelectLineColumn(int line, int column)
    {
        if (editor.Document.LineCount == 0)
            return;

        line = Math.Clamp(line + 1, 1, editor.Document.LineCount);
        var documentLine = editor.Document.GetLineByNumber(line);
        var offset = documentLine.Offset + Math.Clamp(column, 0, documentLine.Length);
        // The document line already gives a raw offset. Converting it to LF and
        // back scanned the entire chart several times for every followed note.
        editor.Select(offset, 0);
        editor.CaretOffset = offset;
        editor.ScrollTo(line, offset - documentLine.Offset + 1);
        editor.TextArea.Caret.BringCaretToView();
    }

    // Moves the caret with the playback. The view stays as it is until the slot leaves its middle, and then moves far
    // enough to rest again for a while.
    public void Follow(int line, int column, int length)
    {
        if (line >= editor.Document.LineCount) return;
        var documentLine = editor.Document.GetLineByNumber(line + 1);
        column = Math.Clamp(column, 0, documentLine.Length);
        editor.Select(documentLine.Offset + column, 0);
        editor.CaretOffset = documentLine.Offset + column;

        var view = editor.TextArea.TextView;
        var start = view.GetVisualPosition(new TextViewPosition(line + 1, column + 1), VisualYPosition.LineTop);
        var end = view.GetVisualPosition(new TextViewPosition(line + 1, Math.Min(column + length, documentLine.Length) + 1), VisualYPosition.LineBottom);
        var (width, height) = (view.ActualWidth, view.ActualHeight);
        if (start.Y - view.ScrollOffset.Y < height * .15 || end.Y - view.ScrollOffset.Y > height * .75)
            editor.ScrollToVerticalOffset(Math.Max(0, start.Y - height * .3));
        var margin = view.WideSpaceWidth * 4;
        if (!editor.WordWrap && (start.X - view.ScrollOffset.X < margin || end.X - view.ScrollOffset.X > width - margin))
            editor.ScrollToHorizontalOffset(end.X < width - margin ? 0 : Math.Max(0, start.X - width * .15));
    }

    public int FindNext(string text)
    {
        if (string.IsNullOrEmpty(text))
            return -1;

        var source = Text;
        var start = Math.Clamp(CaretOffset, 0, source.Length);
        var found = source.IndexOf(text, start, StringComparison.CurrentCultureIgnoreCase);
        if (found < 0 && start > 0)
            found = source.IndexOf(text, 0, start, StringComparison.CurrentCultureIgnoreCase);
        return found;
    }

    internal int RawToNormalizedOffset(int rawOffset)
    {
        RefreshText();
        var raw = rawText;
        rawOffset = Math.Clamp(rawOffset, 0, raw.Length);
        if (!hasCrLf) return rawOffset;
        var normalized = 0;
        for (var i = 0; i < rawOffset; i++)
        {
            if (raw[i] == '\r' && i + 1 < raw.Length && raw[i + 1] == '\n')
                continue;
            normalized++;
        }
        return normalized;
    }

    internal int NormalizedToRawOffset(int normalizedOffset)
    {
        RefreshText();
        var raw = rawText;
        normalizedOffset = Math.Clamp(normalizedOffset, 0, normalizedText.Length);
        if (!hasCrLf) return normalizedOffset;
        var normalized = 0;
        for (var i = 0; i < raw.Length; i++)
        {
            if (normalized == normalizedOffset)
                return i;
            if (raw[i] == '\r' && i + 1 < raw.Length && raw[i + 1] == '\n')
                continue;
            normalized++;
        }
        return raw.Length;
    }

    private void RefreshText()
    {
        var document = editor.Document;
        if (ReferenceEquals(textVersion, document.Version)) return;
        rawText = document.Text;
        normalizedText = rawText.Replace("\r\n", "\n").Replace('\r', '\n');
        hasCrLf = rawText.Length != normalizedText.Length;
        textVersion = document.Version;
    }
}
