using MajdataEdit.Editor;

namespace MajdataEdit;

// Each note is written as head|body. "+" joins the pieces of a note that something else interrupts, "?" marks a whole slot.
internal static class NoteTextTests
{
    private static readonly (string Chart, string Notes)[] cases =
    {
        ("(120){8}1-5[4:1]/3h[8:1],B1,", "1|-5[4:1]  |3h[8:1]  B1|"),
        ("(120){4}1,2,,3,", "1|  2|  3|"),
        ("(120){4}12,34,", "1|  2|  3|  4|"),
        ("(120){4}1/2/3,", "1|  2|  3|"),
        ("(120){4}1b/2x/3bx/4$/5$$,", "1b|  2x|  3bx|  4$|  5$$|"),
        // Same head, chained, wifi, break, EX and headless slides.
        ("(120){4}1-5[4:1]*-3[4:1],", "1|-5[4:1]  |-3[4:1]"),
        ("(120){4}1-5[4:1]*>3[4:1]*v6[4:1]/8,", "1|-5[4:1]  |>3[4:1]  |v6[4:1]  8|"),
        ("(120){4}1-3-5-7[2:1],1-3[8:1]-5[8:1],", "1|-3-5-7[2:1]  1|-3[8:1]-5[8:1]"),
        ("(120){4}1w5[8:1],1V35[2:1],1pp4[2:1],2qq6[2:1],1^3[8:1],", "1|w5[8:1]  1|V35[2:1]  1|pp4[2:1]  2|qq6[2:1]  1|^3[8:1]"),
        ("(120){4}1b-5[8:1],1x-5b[8:1],1bx-5[8:1]b,", "1b|-5[8:1]  1x|-5b[8:1]  1bx|-5[8:1]b"),
        ("(120){4}1?-5[8:1],1!-5[8:1],", "|1?-5[8:1]  |1!-5[8:1]"),
        ("(120){4}1<5[8:1],1>5[8:1],", "1|<5[8:1]  1|>5[8:1]"),
        ("(120){4}1-5[160#8:1],1-5[3##1.5],", "1|-5[160#8:1]  1|-5[3##1.5]"),
        // Holds, touches, mines and borrowed paths.
        ("(120){4}2h[1:1]/7hx[#1.5],3h,", "|2h[1:1]  |7hx[#1.5]  |3h"),
        ("(120){4}C/E5/B1f,Ch[2:1],A1h[4:1]/D3,", "C|  E5|  B1f|  |Ch[2:1]  |A1h[4:1]  D3|"),
        ("(120){4}1m/2hm[4:1],1m-5[8:1],1-5m[8:1],", "1m|  |2hm[4:1]  1m|-5[8:1]  1|-5m[8:1]"),
        ("(120){4}1~[5-7[8:1]],A1-B3[8:1],XD1[8:1],", "|1~[5-7[8:1]]  A1|-B3[8:1]  |XD1[8:1]"),
        // One after the other within a slot.
        ("(120){4}1`2`3,4`5h[8:1],", "1|  2|  3|  4|  |5h[8:1]"),
        ("(120){4}1/2`3-7[8:1]*-6[8:1],", "1|  2|  3|-7[8:1]  |-6[8:1]"),
        // Spaces, line breaks and comments inside a slot.
        ("(120){4} 1 - 5 [4:1] / 3 ,", "1|- 5 [4:1]  3|"),
        ("(120){4}\n\n1/\n 2-6[8:1]\n,3,", "1|  2|-6[8:1]  3|"),
        ("(120){4}1-\n5[8:1],", "1|-+5[8:1]"),
        ("(120){4}1-5 |* 3/4, *| [8:1]/2,", "1|-5+[8:1]  2|"),
        ("(120){4}1/ || 7,8\n2,3,", "1|  2|  3|"),
        ("|| 1,2,3\n(120){4}1,|*4,5*|2,", "1|  2|"),
        // Commands before and between notes.
        ("(120){4}<HS*2>1,<SV*0.5><HS*1>2/3,", "1|  2|  3|"),
        ("(120){4}1<HS*2>/2,1/<HS*2>2-5[8:1],", "1|  2|  1|  2|-5[8:1]"),
        ("(120){4}1<5<HS*2>[8:1],", "1|<5+[8:1]"),
        ("(120){4}1,(240){8}2,{16}(60)3-5[8:1],", "1|  2|  3|-5[8:1]"),
        ("(120){4}\n@3/4\n1,\n@start\n2,3/\n@4/4\n4,", "1|  2|"),
        // Other note streams.
        ("(120){4}1,@{8}5,6/7,,8-4[8:1],\n2,", "1|  5|  6|  7|  8|-4[8:1]  2|"),
        ("(120){4}1,@*{8}B1,\n || a, b\n<SV*2>B4/C,(240)1,*@2,", "1|  B1|  B4|  C|  1|  2|"),
        ("(120){4}1,@{8}1 `2/3<HS*2>,\n3,@{4}4,", "1|  1|  2|  3|  3|  4|"),
        // A slot with an error has no notes.
        ("(120){4}1/9,2-,3,", "3|"),
        ("(120){4}1,2", "1|"),
        ("", "")
    };

    internal static void Run()
    {
        foreach (var (chart, expected) in cases) Check(chart, expected);
        // Nothing may depend on where in the chart a slot is.
        var all = string.Join("\n", cases.Select(item => item.Chart).Where(chart => chart.EndsWith(',') && !chart.Contains("@{")));
        Check(all, string.Join("  ", cases.Where(item => item.Chart.EndsWith(',') && !item.Chart.Contains("@{")).Select(item => item.Notes)));
        CheckTimes();
    }

    private static void Check(string chart, string expected)
    {
        SimaiProcess.ClearData();
        SimaiProcess.Serialize(chart);
        var lines = chart.Split('\n');
        string Text(NoteTextRanges.Piece[] pieces) => string.Join("+", pieces.Select(piece => lines[piece.Line].Substring(piece.Column, piece.Length)));
        var found = NoteTextRanges.Find(chart, SimaiProcess.notelist, SimaiProcess.waveTimingList)
            .OrderBy(note => note.Head.Concat(note.Body).Min(piece => (piece.Line, piece.Column)))
            .Select(note => (note.IsExact ? "" : "?") + Text(note.Head) + "|" + Text(note.Body));
        var actual = string.Join("  ", found);
        if (actual != expected) throw new InvalidOperationException($"{chart}\nexpected {expected}\nfound    {actual}");
    }

    private static void CheckTimes()
    {
        SimaiProcess.ClearData();
        SimaiProcess.first = 0;
        const string chart = "(120){4}1-5[4:1]/3h[1:1],,,,,,,,8,";
        SimaiProcess.Serialize(chart);
        var karaoke = new KaraokeTimeline(chart, SimaiProcess.notelist, SimaiProcess.waveTimingList);
        var active = new List<KaraokeTimeline.Span>();
        string At(double time)
        {
            karaoke.Find(time, active);
            return string.Join(" ", active.OrderBy(span => span.Start).ThenByDescending(span => span.IsSlide)
                .Select(span => $"{(span.IsSlide ? "slide" : "note")} {span.Progress(time):0.##} {span.Opacity(time):0.##}"));
        }
        // The star waits one beat of half a second and then moves for another.
        foreach (var (time, expected) in new[]
                 {
                     (-1d, ""), (0d, "slide 0 1 note 0 1"), (.4, "slide 0 1 note 0.2 1"), (.75, "slide 0.5 1 note 0.38 1"),
                     (1, "slide 1 1 note 0.5 1"), (1.28, "slide 1 0.5 note 0.64 1"), (1.5, "note 0.75 1"), (2.6, ""), (4.03, "note 1 1"), (4.6, "")
                 })
            if (At(time) != expected) throw new InvalidOperationException($"At {time} expected '{expected}', found '{At(time)}'");
    }
}
