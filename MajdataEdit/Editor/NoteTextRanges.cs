using System.Globalization;
using MajdataCore;

namespace MajdataEdit.Editor;

// Finds the text of every note. Lines and columns count from zero, like those of the parser.
internal static class NoteTextRanges
{
    internal readonly record struct Piece(int Line, int Column, int Length);

    // A tap is all head, a hold all body, a slide has its star in front. Without IsExact this is the text of the
    // whole slot, because the notes in it could not be told apart, and Note is the last of them to end.
    internal sealed record NoteText(SimaiTimingPoint Timing, SimaiNote Note, Piece[] Head, Piece[] Body, bool IsExact);

    // Text without its white space, commands and comments, and where each character stands.
    private readonly record struct Written(string Text, List<int> Offsets)
    {
        internal Written Part(int start, int length) => new(Text.Substring(start, length), Offsets.GetRange(start, length));
    }

    internal static double EndOf(SimaiTimingPoint timing, SimaiNote note) =>
        note.noteType == SimaiNoteType.Slide ? note.slideStartTime + note.slideTime : timing.time + Math.Max(0, note.holdTime);

    internal static List<NoteText> Find(string text, IEnumerable<SimaiTimingPoint> notes, IEnumerable<SimaiTimingPoint> slots)
    {
        var lines = new List<int> { 0 };
        for (var index = text.IndexOf('\n'); index >= 0; index = text.IndexOf('\n', index + 1)) lines.Add(index + 1);
        var overlayStarts = new Dictionary<int, int>();
        foreach (var stream in slots.Where(slot => slot.streamIndex > 0).GroupBy(slot => slot.streamIndex))
        {
            var before = -1;
            foreach (var comma in stream.Select(slot => slot.sourcePosition).OrderBy(position => position))
            {
                overlayStarts[comma] = (before < 0 ? FindOverlay(text, comma) : before) + 1;
                before = comma;
            }
        }
        var result = new List<NoteText>();
        foreach (var slot in notes.GroupBy(point => point.sourcePosition))
        {
            var points = slot.OrderBy(point => point.time).ToArray();
            var first = points[0];
            var overlay = first.streamIndex > 0;
            var start = overlay ? overlayStarts.GetValueOrDefault(slot.Key, slot.Key)
                : first.rawTextPositionY < lines.Count ? lines[first.rawTextPositionY] + first.rawTextPositionX : slot.Key;
            if (start >= slot.Key || slot.Key >= text.Length) continue;
            var written = Read(text, start, slot.Key, overlay);
            var groups = Split(written, '`');
            // An overlay has no beat for an empty part.
            if (overlay) groups.RemoveAll(group => group.Text.Length == 0);
            var exact = new List<NoteText>();
            var certain = groups.Count == points.Length;
            for (var index = 0; certain && index < points.Length; index++)
                certain = AddNotes(text, lines, groups[index], points[index], exact);
            if (certain) result.AddRange(exact);
            else if (points.SelectMany(point => point.getNotes().Select(note => (Point: point, Note: note)))
                         .OrderBy(item => EndOf(item.Point, item.Note)).LastOrDefault() is { Note: not null } last)
                result.Add(new NoteText(last.Point, last.Note, Array.Empty<Piece>(), Pieces(text, lines,
                    Enumerable.Range(start, slot.Key - start).Where(offset => !char.IsWhiteSpace(text[offset]))), false));
        }
        return result;
    }

    // The character before the first slot of an overlay stream.
    private static int FindOverlay(string text, int comma)
    {
        for (var index = text.LastIndexOf('@', comma); index >= 0; index = index > 0 ? text.LastIndexOf('@', index - 1) : -1)
        {
            if (text[index + 1] == '*') return index + 1;
            if (text[index + 1] == '{') return index;
        }
        return comma;
    }

    // Skips what SimaiProcess.Serialize leaves out between the first character of a note and its comma.
    private static Written Read(string text, int start, int comma, bool overlay)
    {
        var characters = new System.Text.StringBuilder();
        var offsets = new List<int>();
        for (var index = start; index < comma; index++)
        {
            var character = text[index];
            if (character == '|' && text[index + 1] is '|' or '*' && Comment(index) is var comment and >= 0)
            {
                index = comment;
                continue;
            }
            if (character == '<' && Command(index) is var command and >= 0)
            {
                index = command;
                continue;
            }
            if (overlay && (character == '(' && End(')') is var end and >= 0 && float.TryParse(text.AsSpan(index + 1, end - index - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out _) ||
                character == '{' && End('}') is var close and >= 0 && int.TryParse(text.AsSpan(index + 1, close - index - 1), out _)))
            {
                index = End(character == '(' ? ')' : '}');
                continue;
            }
            if (char.IsWhiteSpace(character)) continue;
            characters.Append(character);
            offsets.Add(index);

            int End(char closing) => text.IndexOf(closing, index, comma - index);
        }
        return new(characters.ToString(), offsets);

        int Comment(int index)
        {
            var end = text[index + 1] == '|' ? text.IndexOf('\n', index) : text.IndexOf("*|", index + 2, StringComparison.Ordinal) + 1;
            return end <= 0 ? comma : end;
        }
        int Command(int index)
        {
            var close = AlphaCommandBoundary.FindClose(text, index);
            return close >= 0 && (AlphaCommandBoundary.IsPotentialStart(text, index) || !overlay && SimaiProcess.NamesKnownAlphaCommand(text[(index + 1)..close])) ? close : -1;
        }
    }

    private static List<Written> Split(Written written, char separator)
    {
        var parts = new List<Written>();
        var start = 0;
        foreach (var part in written.Text.Split(separator))
        {
            parts.Add(written.Part(start, part.Length));
            start += part.Length + 1;
        }
        return parts;
    }

    // Whether the text is really what the parser made these notes of.
    private static bool AddNotes(string text, List<int> lines, Written group, SimaiTimingPoint point, List<NoteText> result)
    {
        if (group.Text != string.Concat(point.notesContent.Where(character => !char.IsWhiteSpace(character)))) return false;
        var written = new List<Written>();
        var start = 0;
        var parts = NoteSlotParser.SplitTopLevel(group.Text);
        // Two keys may be written without a slash between them.
        var gap = parts.Sum(part => part.Length) == group.Text.Length ? 0 : 1;
        foreach (var part in parts)
        {
            var own = group.Part(start, part.Length);
            while (NoteExpressionParser.TryFindInlinedCommand(own.Text, out _, out var open, out var close))
            {
                own.Offsets.RemoveRange(open, close - open + 1);
                own = own with { Text = own.Text.Remove(open, close - open + 1) };
            }
            if (own.Text.Length > 0) written.AddRange(Split(own, '*'));
            start += part.Length + gap;
        }
        var notes = point.getNotes();
        // A note with an error in it leaves the slot without notes.
        if (notes.Count == 0) return true;
        if (notes.Count != written.Count) return false;
        for (var index = 0; index < notes.Count; index++)
        {
            var (note, own) = (notes[index], written[index]);
            var head = note.noteType is SimaiNoteType.Tap or SimaiNoteType.Touch ? own.Text.Length
                : note.noteType != SimaiNoteType.Slide || note.isTrajectoryOnly || note.isSlideNoHead ? 0 : HeadLength(own.Text);
            result.Add(new NoteText(point, note, Pieces(text, lines, own.Offsets.Take(head)), Pieces(text, lines, own.Offsets.Skip(head)), true));
        }
        return true;
    }

    private static int HeadLength(string slide)
    {
        var depth = 0;
        for (var index = 1; index < slide.Length; index++)
        {
            if (slide[index] == '[') depth++;
            else if (slide[index] == ']') depth--;
            else if (depth == 0 && SlidePathParser.ContainsSlideShape(slide[index].ToString())) return index;
        }
        return 0;
    }

    private static Piece[] Pieces(string text, List<int> lines, IEnumerable<int> offsets)
    {
        var pieces = new List<Piece>();
        foreach (var offset in offsets)
        {
            var line = lines.BinarySearch(offset);
            if (line < 0) line = ~line - 1;
            var column = offset - lines[line];
            // Spaces inside a note belong to it, a command or comment does not.
            if (pieces.Count > 0 && pieces[^1] is var last && last.Line == line &&
                string.IsNullOrWhiteSpace(text[(lines[line] + last.Column + last.Length)..offset]))
                pieces[^1] = last with { Length = column + 1 - last.Column };
            else pieces.Add(new Piece(line, column, 1));
        }
        return pieces.ToArray();
    }
}
