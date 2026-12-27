using Avalonia.Input.TextInput;

namespace MajdataEdit.Editor;

// Shows the text an input method is still composing inside the line. AvaloniaEdit's own client
// reports that it cannot, and macOS draws nothing by itself.
internal sealed class PreeditText : VisualLineElementGenerator
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextArea, PreeditText> attached = new();
    private readonly TextArea area;
    private readonly Client client;
    private string text = "";
    private int offset;
    private bool updating;
    private bool committing, inserted;
    private string? late;
    // The view reports scrolling while it takes over another document. Caret, selection and line
    // heights belong to the new one only once the area reports the change itself.
    private TextDocument? settled;

    private PreeditText(TextArea area)
    {
        this.area = area;
        client = new Client(this);
        settled = area.Document;
        // The text area answers this event in a class handler, which runs first.
        area.AddHandler(InputElement.TextInputMethodClientRequestedEvent, (_, e) => { if (!area.IsReadOnly) e.Client = client; });
        area.Caret.PositionChanged += (_, _) =>
        {
            if (!updating && text.Length > 0 && area.Caret.Offset != offset) client.Abandon();
            client.CaretMoved();
        };
        area.TextView.ScrollOffsetChanged += (_, _) => client.CaretMoved();
        area.LostFocus += (_, _) => Show("");
        // The shortcut that committed the text passes here too, already handled.
        area.AddHandler(InputElement.KeyDownEvent, (_, e) => { if (!e.Handled) late = null; }, RoutingStrategies.Tunnel, true);
        area.AddHandler(InputElement.TextInputEvent, (_, e) =>
        {
            if (committing) inserted = true;
            else if (late != null && Letters(e.Text) == late) e.Handled = true;
            late = null;
        }, RoutingStrategies.Tunnel);
        area.DocumentChanged += (_, _) => { settled = area.Document; Show(""); client.CaretMoved(); };
    }

    internal static void Attach(TextEditor editor)
    {
        var area = editor.TextArea;
        var preedit = new PreeditText(area);
        attached.Add(area, preedit);
        area.TextView.ElementGenerators.Add(preedit);
        // Avalonia asks for the client only when the focus moves, and the area can have it while no chart is open.
        editor.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextEditor.IsReadOnlyProperty) return;
            preedit.Show("");
            area.RaiseEvent(new TextInputMethodClientRequeryRequestedEventArgs { RoutedEvent = InputMethod.TextInputMethodClientRequeryRequestedEvent });
        };
    }

    // Turns the text that is being composed into ordinary text, as it is on screen.
    internal static void Commit(TextArea area)
    {
        if (attached.TryGetValue(area, out var preedit) && preedit.text.Length > 0) preedit.Commit();
    }

    private void Commit()
    {
        var composed = text;
        (committing, inserted) = (true, false);
        // The input method may insert the letters itself, during this call or after it.
        try { client.Abandon(); }
        finally { committing = false; }
        if (inserted) return;
        area.PerformTextInput(composed);
        late = Letters(composed);
    }

    private static string Letters(string? value) => string.Concat((value ?? "").Where(char.IsLetterOrDigit));

    private void Show(string value)
    {
        if (updating || value == text) return;
        updating = true;
        try
        {
            var view = area.TextView;
            if (text.Length > 0 && offset <= view.Document?.TextLength) view.Redraw(offset, 0);
            text = value;
            if (view.Document == null) return;
            offset = area.Caret.Offset;
            view.Redraw(offset, 0);
            var location = area.Caret.Location;
            var line = view.GetOrConstructVisualLine(view.Document.GetLineByNumber(location.Line));
            var column = line.GetVisualColumn(offset - line.FirstDocumentLine.Offset);
            // The composed text is one element without document length, so both of its sides are the same offset.
            area.Caret.Position = new TextViewPosition(location, text.Length > 0 ? column + 1 : column);
        }
        finally { updating = false; }
        if (text.Length > 0) area.Caret.BringCaretToView();
    }

    public override int GetFirstInterestedOffset(int startOffset) => text.Length > 0 && startOffset <= offset ? offset : -1;

    public override VisualLineElement? ConstructElement(int position) => text.Length > 0 && position == offset ? new Element(text) : null;

    private sealed class Element(string text) : FormattedTextElement(text, 0)
    {
        public override Avalonia.Media.TextFormatting.TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
        {
            TextRunProperties.SetTextDecorations(TextDecorations.Underline);
            return base.CreateTextRun(startVisualColumn, context);
        }
    }

    private sealed class Client(PreeditText owner) : TextInputMethodClient
    {
        private TextArea Area => owner.area;
        private bool Ready => Area.Document != null && Area.Document == owner.settled;
        private DocumentLine Line => Area.Document.GetLineByNumber(Area.Caret.Line);

        public override Visual TextViewVisual => Area;
        public override bool SupportsPreedit => true;
        public override bool SupportsSurroundingText => true;
        public override string SurroundingText => Ready ? Area.Document.GetText(Line) : "";

        // Offsets inside the caret's line, like SurroundingText.
        public override TextSelection Selection
        {
            get
            {
                if (!Ready) return default;
                var line = Line;
                int At(int position) => Math.Clamp(position, line.Offset, line.EndOffset) - line.Offset;
                return Area.Selection.SurroundingSegment is { } selected ? new(At(selected.Offset), At(selected.EndOffset))
                    : new(At(Area.Caret.Offset), At(Area.Caret.Offset));
            }
            set
            {
                if (!Ready) return;
                var line = Line;
                int At(int position) => line.Offset + Math.Clamp(position, 0, line.Length);
                Area.Selection = AvaloniaEdit.Editing.Selection.Create(Area, At(value.Start), At(value.End));
                Area.Caret.Offset = At(value.End);
            }
        }

        // The candidate window belongs under the start of the composed text.
        public override Rect CursorRectangle
        {
            get
            {
                var view = Area.TextView;
                if (!Ready) return default;
                var origin = view.TranslatePoint(default, Area);
                var position = new TextViewPosition(Area.Caret.Location);
                var top = view.GetVisualPosition(position, AvaloniaEdit.Rendering.VisualYPosition.LineTop) - view.ScrollOffset;
                var bottom = view.GetVisualPosition(position, AvaloniaEdit.Rendering.VisualYPosition.LineBottom) - view.ScrollOffset;
                return new Rect(top + origin, new Size(1, bottom.Y - top.Y));
            }
        }

        public override void SetPreeditText(string? value)
        {
            if (!string.IsNullOrEmpty(value)) owner.late = null;
            owner.Show(value ?? "");
        }
        internal void Abandon() { owner.Show(""); RequestReset(); }
        internal void CaretMoved()
        {
            RaiseSurroundingTextChanged();
            RaiseSelectionChanged();
            RaiseCursorRectangleChanged();
        }
    }
}
