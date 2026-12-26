namespace MajdataEdit.Editor;

// Every coloured token is a text run of its own that Avalonia shapes, records and draws, also when
// it is thousands of columns to the right of the window. Only runs near the window are coloured.
internal sealed partial class SimaiColorizer
{
    private TextEditor owner = null!;
    private double left, right;

    partial void WatchViewport(TextEditor editor)
    {
        owner = editor;
        var view = editor.TextArea.TextView;
        void Moved()
        {
            var width = owner.Bounds.Width;
            var offset = view.HorizontalOffset;
            if (offset >= left && offset + width <= right) return;
            left = Math.Max(0, offset - width);
            right = offset + 2 * width;
            view.Redraw();
        }
        view.ScrollOffsetChanged += (_, _) => Moved();
        editor.SizeChanged += (_, _) => Moved();
    }

    partial void LimitToViewport(ReadOnlySpan<char> text, ref int first, ref int last)
    {
        var view = CurrentContext.TextView;
        // Wrapped rows are all on screen, and columns say nothing about positions in a proportional font.
        if (owner.WordWrap || !CurrentContext.GlobalTextRunProperties.Typeface.GlyphTypeface.Metrics.IsFixedPitch) return;
        const int widest = 2; // A Chinese character or a symbol from another font.
        double least = 0, most = 0;
        first = last = text.Length;
        for (var index = 0; index < text.Length; index++)
        {
            if (first == text.Length && most >= left) first = index;
            if (least > right) { last = index; break; }
            least += view.WideSpaceWidth;
            most += view.WideSpaceWidth * (text[index] switch { '\t' => view.Options.IndentationSize, < '\u0100' => 1, _ => widest });
        }
    }
}
