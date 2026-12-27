using MajdataCore;

namespace MajdataEdit.Editor;

internal enum KaraokeColor { Tap, Slide, Each, Break, Touch, Mine }

// What is lit in the text at a given time, and how far.
internal sealed class KaraokeTimeline
{
    private const double FadeSeconds = .5;
    // A tap shines for a moment, then fades like everything else.
    private const double FlashSeconds = .06;

    internal sealed class Span
    {
        internal NoteTextRanges.Piece[] Head { get; init; } = Array.Empty<NoteTextRanges.Piece>();
        internal NoteTextRanges.Piece[] Body { get; init; } = Array.Empty<NoteTextRanges.Piece>();
        internal KaraokeColor HeadColor { get; init; }
        internal KaraokeColor BodyColor { get; init; }
        internal bool IsSlide { get; init; }
        internal double Start { get; init; }
        internal double FillStart { get; init; }
        internal double FillEnd { get; init; }
        internal double End => FillEnd + FadeSeconds;

        internal double Progress(double time) => FillEnd <= FillStart ? 1 : Math.Clamp((time - FillStart) / (FillEnd - FillStart), 0, 1);
        internal double Opacity(double time) => Math.Clamp((End - time) / (FadeSeconds - FlashSeconds), 0, 1);
    }

    private readonly Span[] spans;
    // The latest end among all spans up to each one.
    private readonly double[] ends;

    internal KaraokeTimeline(string text, IReadOnlyCollection<SimaiTimingPoint> notes, IEnumerable<SimaiTimingPoint> slots)
    {
        spans = NoteTextRanges.Find(text, notes, slots).Select(CreateSpan)
            .Where(span => double.IsFinite(span.FillStart) && double.IsFinite(span.FillEnd)).OrderBy(span => span.Start).ToArray();
        ends = new double[spans.Length];
        for (var index = 0; index < ends.Length; index++) ends[index] = Math.Max(spans[index].End, index > 0 ? ends[index - 1] : spans[index].End);
    }

    internal void Find(double time, List<Span> result)
    {
        result.Clear();
        var (low, high) = (0, spans.Length);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (spans[middle].Start <= time) low = middle + 1;
            else high = middle;
        }
        for (var index = low - 1; index >= 0 && ends[index] > time; index--)
            if (spans[index].End > time) result.Add(spans[index]);
    }

    private static Span CreateSpan(NoteTextRanges.NoteText text)
    {
        var (timing, note) = (text.Timing, text.Note);
        var isTouch = note.noteType is SimaiNoteType.Touch or SimaiNoteType.TouchHold or SimaiNoteType.NoiseZone || note.isTouchSlide && note.touchArea != 'K';
        var head = note.isMineHead ? KaraokeColor.Mine : note.isBreak ? KaraokeColor.Break : timing.isEach ? KaraokeColor.Each
            : isTouch ? KaraokeColor.Touch : KaraokeColor.Tap;
        var isSlide = note.noteType == SimaiNoteType.Slide;
        var body = !isSlide ? head : note.isMineSlide ? KaraokeColor.Mine : note.isSlideBreak ? KaraokeColor.Break
            : EachRule.TrailsAreEach(timing.getNotes().Count(other => other.noteType == SimaiNoteType.Slide && !other.isTrajectoryOnly)) ? KaraokeColor.Each
            : KaraokeColor.Slide;
        var end = NoteTextRanges.EndOf(timing, note);
        return new Span
        {
            Head = text.Head, Body = text.Body, HeadColor = isSlide && head == KaraokeColor.Tap ? body : head, BodyColor = body, IsSlide = isSlide,
            Start = timing.time, FillStart = isSlide ? note.slideStartTime : timing.time, FillEnd = end
        };
    }
}
