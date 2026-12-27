using MajdataCore;
using MajdataEdit.Effects;

var checks = 0;
void Check(bool condition, string what)
{
    checks++;
    if (!condition) throw new Exception(what);
}

// A new command is valid in every state, and reads back as itself.
foreach (var effect in EffectCatalog.All)
{
    Check(AlphaCommandGrammar.TryFind(effect.Name, out var grammar), effect.Name);
    foreach (var state in new[] { EffectState.On, EffectState.Moment, EffectState.Off })
    {
        var command = EffectCommand.Create(effect);
        if (state == EffectState.Moment && !command.HasMoment || state == EffectState.Off && command.IsCaption) continue;
        command.State = state;
        Valid(command);
        foreach (var parameter in effect.Parameters.Where(parameter => parameter.Input == EffectInput.Check))
        {
            command[parameter.Name] = "False";
            Valid(command);
        }
        if (!command.IsNote || state == EffectState.Off) continue;
        command.Targets.UnionWith(grammar!.targets);
        Valid(command);
    }
}

void Valid(EffectCommand command)
{
    var text = command.Build();
    Check(AlphaCommandGrammar.TryValidate(text, 150, out var error), text + ": " + error);
    Check(EffectCommand.Read(text)?.Build() == text, text + " reads back as " + EffectCommand.Read(text)?.Build());
}

// Written commands keep their spelling. Null: left alone.
foreach (var (text, expected) in new (string, string?)[]
{
    ("SV*2", "SV*2"), ("SV*NULL", "SV*NULL"), ("HS*tap=2,hold=2", "HS*tap=2,hold=2"), ("sv* 2 ", "SV*2"),
    ("SV*tap=2,hold=0.5", null), ("SV*(1,2,8:1,linear)", null), ("SIZE*(1.2,0.8)", null), ("COLOR*#00BBFF", "COLOR*#00BBFF"),
    ("COLOR*noise=FF0000", "COLOR*blockarea=FF0000"),
    ("INNERBRIGHTNESS*(0.5,8:1)", "INNERBRIGHTNESS*(0.5,8:1)"), ("OUTERBRIGHTNESS*(Default,0.2)", "OUTERBRIGHTNESS*(Default,0.2)"),
    ("ZOOM*(True,1.5)", "ZOOM*(True,1.5)"), ("ZOOM*(Instant,1.5,4:1)", "ZOOM*(Instant,1.5,4:1)"), ("ZOOM*(False,0.3)", "ZOOM*(False,0.3)"),
    ("ZOOM*(0.2,0.8,0.3,0.7)", null), ("ZOOM*(1,0.5)", null), ("ZOOM*(True)", null), ("NEON*(True,1)", null),
    ("VIGNETTE*(True,0.5,0.3,)", "VIGNETTE*(True,0.5,0.3)"), ("VIGNETTE*(True,0.5,False)", "VIGNETTE*(True,0.5,False)"),
    ("ROTATE*(True,30,8:1,True)", "ROTATE*(True,30,8:1,True)"), ("ROTATE*(Instant,90,4:1,False)", "ROTATE*(Instant,90,4:1,False)"),
    ("ROTATE*(False,True)", null), ("MOVE*(True,0.1,-0.2,True)", "MOVE*(True,0.1,-0.2,True)"),
    ("SHAKE*(True,1,12)", "SHAKE*(True,1,12)"), ("SHAKE*(True,1,12,30)", "SHAKE*(True,1,12,30)"),
    ("SHAKE*(True,1,12,,0.5)", "SHAKE*(True,1,12,,0.5)"), ("SHAKE*(Instant,1,12,90,0.5)", "SHAKE*(Instant,1,12,90,0.5)"),
    ("TEXT*(\"a,b\",2:1,0.2,0.3,44,Allerta,0,Fade,0.3,00BBFF,TopLeft)", "TEXT*(\"a,b\",2:1,0.2,0.3,44,Allerta,0,Fade,0.3,00BBFF,TopLeft)"),
    ("TEXT*(\"a\",2,,,44)", "TEXT*(\"a\",2,,,44)"), ("TEXT*(\"a=b\",2,origin=Center)", "TEXT*(\"a=b\",2,origin=Center)"),
    ("TEXT*(\"a\",origin=Center,2,font=Allerta)", "TEXT*(\"a\",2,font=Allerta,origin=Center)")
})
    Check(EffectCommand.Read(text)?.Build() == expected, text + " became " + EffectCommand.Read(text)?.Build());

// Changing one value leaves the others as they were written.
var changed = EffectCommand.Read("ROTATE*(True,30,8:1,True)")!;
changed["amount"] = "45";
Check(changed.Build() == "ROTATE*(True,45,8:1,True)", changed.Build());
changed["time"] = "";
Check(changed.Build() == "ROTATE*(True,45,True)", changed.Build());
var caption = EffectCommand.Read("TEXT*(\"a\",2,,,44)")!;
caption["color"] = "00BBFF";
Check(caption.Build() == "TEXT*(\"a\",2,,,44,,,,,00BBFF)", caption.Build());

// A command goes in front of the notes, behind tempo, division and other commands. ^ marks the place.
foreach (var marked in new[]
{
    "1,^2,3,", "1,\n(150){4}^2,", "1,<SV*2>^3,", "1,\n<SV*2>\n{8}^3,", "1,\n<SV*2>^\n3,", "1,^,3,", "1,\n^2,", "1,^|| note\n2,", "(150){4}^1,2,", "@*{8}^1,2,"
})
{
    var place = marked.IndexOf('^');
    var text = marked.Remove(place, 1);
    var start = text.LastIndexOf(',', Math.Max(0, place - 1)) + 1;
    var slot = EffectSlot.Scan(text, start, text.IndexOf(',', place));
    Check(slot.Insert == place, $"{marked.Replace("\n", "\\n")}: {slot.Insert}");
    var with = text.Insert(place, "<ZOOM*(True,2)>");
    Check(AlphaCommandBoundary.TryGetToken(with, place, out var added) && added.isKnown, with);
}
var two = EffectSlot.Scan("<SV*2><HS*3>1,", 0, 13);
Check(two.Commands.Count == 2 && two.At(6)?.name == "HS" && two.At(2)?.name == "SV" && two.At(12)?.name == "HS" && two.At(13) == null, "Commands at the caret");

// A beat is a quarter note.
foreach (var (beats, text) in new[] { (0.5, "8:1"), (1, "4:1"), (2, "2:1"), (4, "1:1"), (3, "4:3"), (0.25, "16:1"), (8, "1:2") })
    Check(EffectTime.Beats(beats) == text && EffectTime.TryBeats(text, out var back) && Math.Abs(back - beats) < 1e-6, beats + " beats: " + EffectTime.Beats(beats));

Console.WriteLine($"Effect commands: {checks} checks passed");
