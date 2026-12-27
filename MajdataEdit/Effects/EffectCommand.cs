using System.Globalization;
using MajdataCore;

namespace MajdataEdit.Effects;

internal enum EffectState { On, Moment, Off }

/// <summary>A command as the panel shows it. Arguments keep the spelling they were written in.</summary>
internal sealed class EffectCommand
{
    internal readonly EffectDefinition Effect;
    internal readonly AlphaCommandDescriptor Grammar;
    internal EffectState State;
    internal readonly Dictionary<string, string> Values = new();
    internal readonly HashSet<string> Targets = new();
    private bool positional;

    private EffectCommand(EffectDefinition effect)
    {
        Effect = effect;
        AlphaCommandGrammar.TryFind(effect.Name, out var found);
        Grammar = found!;
    }

    internal string this[string name]
    {
        get => Values.GetValueOrDefault(name, "");
        set { if (value.Length == 0) Values.Remove(name); else Values[name] = value; }
    }

    internal bool IsNote => Grammar.category == AlphaCommandCategory.Note;
    internal bool IsCaption => Grammar.kind == AlphaCommandKind.Subtitle;
    internal bool HasMoment => Grammar.kind == AlphaCommandKind.Effect;

    internal static EffectCommand Create(EffectDefinition effect)
    {
        var command = new EffectCommand(effect);
        foreach (var parameter in effect.Parameters)
            if (parameter.Input != EffectInput.Check) command[parameter.Name] = parameter.Default;
        return command;
    }

    /// <summary>Null for a command that Build could not write back with the same meaning.</summary>
    internal static EffectCommand? Read(string token)
    {
        if (!AlphaCommandGrammar.TrySplitToken(token, out var name, out var body) ||
            EffectCatalog.Find(name) is not { } effect || !AlphaCommandGrammar.TryValidate(token, 120f, out _)) return null;
        var command = new EffectCommand(effect);
        var read = command.IsNote ? command.ReadNote(body)
            : AlphaCommandGrammar.TrySplitValues(AlphaCommandGrammar.Unwrap(body), out var values) &&
              (command.IsCaption ? command.ReadCaption(values) : command.ReadPicture(values));
        return read ? command : null;
    }

    private bool ReadNote(string body)
    {
        var value = body;
        if (body.Contains('='))
        {
            AlphaCommandGrammar.TrySplitValues(body, out var pairs);
            var parts = pairs.Select(pair => pair.Split('=', 2)).ToArray();
            value = parts[0][1].Trim();
            if (parts.Any(part => part[1].Trim() != value)) return false;
            foreach (var part in parts) Targets.Add(AlphaCommandGrammar.NormalizeTarget(part[0]));
        }
        if (value.StartsWith('(')) return false;
        if (value.Equals("NULL", StringComparison.OrdinalIgnoreCase)) State = EffectState.Off;
        else this["amount"] = value;
        return true;
    }

    private bool ReadCaption(List<string> values)
    {
        this["content"] = values[0];
        positional = values.Count > 1 && values.Skip(1).All(value => !value.Contains('='));
        for (var index = 1; index < values.Count; index++)
        {
            var pair = values[index].Split('=', 2);
            if (positional) this[Effect.Parameters[index].Name] = values[index];
            else if (pair.Length == 2) this[pair[0].Trim().ToLowerInvariant()] = pair[1].Trim();
            else this["duration"] = values[index];
        }
        return true;
    }

    private bool ReadPicture(List<string> values)
    {
        if (Grammar.kind == AlphaCommandKind.Display)
        {
            if (values[0].Equals("Default", StringComparison.OrdinalIgnoreCase)) State = EffectState.Off;
            else this["amount"] = values[0];
            if (values.Count > 1) this["time"] = values[1];
            return true;
        }
        var form = AlphaCommandGrammar.ClassifyForm(values[0]);
        if (form == AlphaArgumentFormKind.Plain) return false;
        var rest = values.Skip(1).ToList();
        var last = rest.Count - 1;
        if (form == AlphaArgumentFormKind.StateOff)
        {
            State = EffectState.Off;
            if (last >= 0) this["time"] = rest[0];
            return rest.Count < 2 && !(rest.Count == 1 && bool.TryParse(rest[0], out _));
        }
        var required = Effect.Parameters.TakeWhile(parameter => !parameter.Optional).ToArray();
        if (Effect.Parameters.Any(parameter => parameter.Name == "flag") && last >= required.Length &&
            (rest[last].Length == 0 || bool.TryParse(rest[last], out _)))
        {
            this["flag"] = rest[last];
            rest.RemoveAt(last);
        }
        for (var index = 0; index < required.Length; index++) this[required[index].Name] = rest[index];
        rest.RemoveRange(0, required.Length);
        if (form == AlphaArgumentFormKind.Instant)
        {
            State = EffectState.Moment;
            this["time"] = rest[^1];
            rest.RemoveAt(rest.Count - 1);
        }
        if (rest.Count > 0 && Effect.Parameters.Any(parameter => parameter.Name == "angle"))
        {
            this["angle"] = rest[0];
            rest.RemoveAt(0);
        }
        if (rest.Count > 0) this["time"] = rest[0];
        return true;
    }

    /// <summary>The text between the angle brackets.</summary>
    internal string Build()
    {
        if (IsNote)
        {
            var rule = Targets.Count == 0 ? Grammar.scalar! : Grammar.TypedValueSpec!;
            var value = State == EffectState.On ? this["amount"] : rule.allowsNull ? "NULL" : rule.defaultText;
            return Grammar.name + "*" + (Targets.Count == 0 ? value
                : string.Join(",", Grammar.targets.Where(Targets.Contains).Select(target => target + "=" + value)));
        }
        var values = IsCaption ? CaptionValues() : PictureValues();
        return $"{Grammar.name}*({string.Join(",", values)})";
    }

    /// <summary>Seconds after its beat at which the command has taken full effect.</summary>
    internal double Settled(float bpm)
    {
        if (IsNote) return 0;
        AlphaCommandGrammar.TryParseDuration(this[IsCaption ? "transition" : "time"], bpm, out var seconds);
        return State == EffectState.Moment ? Math.Min(seconds / 2, 0.1) : seconds + 0.02;
    }

    private List<string> CaptionValues()
    {
        var written = Effect.Parameters.Where(parameter => this[parameter.Name].Length > 0).ToArray();
        if (!positional)
            return written.Select(parameter => parameter.Name is "content" or "duration" ? this[parameter.Name]
                : parameter.Name + "=" + this[parameter.Name]).ToList();
        return Effect.Parameters.Take(Array.IndexOf(Effect.Parameters, written[^1]) + 1)
            .Select(parameter => this[parameter.Name]).ToList();
    }

    private List<string> PictureValues()
    {
        var display = Grammar.kind == AlphaCommandKind.Display;
        var values = new List<string>();
        if (State == EffectState.Off) values.Add(display ? "Default" : "False");
        else
        {
            if (!display) values.Add(State == EffectState.On ? "True" : "Instant");
            foreach (var parameter in Effect.Parameters.Where(parameter => !parameter.Optional)) values.Add(this[parameter.Name]);
            if (this["angle"].Length > 0 || Effect.Name == "SHAKE" && State == EffectState.On && this["time"].Length > 0)
                values.Add(this["angle"]);
        }
        if (this["time"].Length > 0) values.Add(this["time"]);
        else if (State == EffectState.Moment) values.Add("4:1");
        if (State != EffectState.Off && this["flag"].Length > 0) values.Add(this["flag"]);
        return values;
    }
}

/// <summary>The commands in front of the notes of one beat, and where another one belongs.</summary>
internal sealed record EffectSlot(IReadOnlyList<AlphaCommandToken> Commands, int Insert)
{
    internal static EffectSlot Scan(string text, int start, int end)
    {
        var commands = new List<AlphaCommandToken>();
        int? insert = null;
        var index = start;
        while (index < end)
        {
            if (char.IsWhiteSpace(text[index])) index++;
            else if (AlphaCommandBoundary.TryGetToken(text, index, out var command))
            {
                commands.Add(command);
                insert = index += command.length;
            }
            else if (text[index] is '(' or '{' && text.IndexOf(text[index] == '(' ? ')' : '}', index) is >= 0 and var close && close < end)
                insert = index = close + 1;
            else if (text[index] == '|' && index + 1 < end && text[index + 1] is '|' or '*')
            {
                insert ??= start;
                var closing = text[index + 1] == '|' ? "\n" : "*|";
                var finish = text.IndexOf(closing, index + 2, StringComparison.Ordinal);
                index = finish < 0 ? end : finish + closing.Length;
            }
            else if (text[index] == '@' || text[index] == '*' && index + 1 < end && text[index + 1] == '@') index++;
            else if (text[index] == '*' && index > start && text[index - 1] == '@') index++;
            else break;
        }
        return new EffectSlot(commands, insert ?? Math.Min(index, end));
    }

    internal AlphaCommandToken? At(int caret)
    {
        foreach (var command in Commands)
            if (caret >= command.start && caret < command.start + command.length) return command;
        foreach (var command in Commands)
            if (caret == command.start + command.length) return command;
        return null;
    }
}

/// <summary>Durations are seconds, or division:count of a whole note. A beat is a quarter.</summary>
internal static class EffectTime
{
    private static readonly int[] Divisions = { 1, 2, 4, 8, 12, 16, 24, 32, 48, 64, 96, 192, 384 };

    internal static string Beats(double beats)
    {
        var parts = (int)Math.Round(Math.Max(0, beats) * 96);
        var division = Divisions.First(value => parts * value % 384 == 0);
        return $"{division}:{parts * division / 384}";
    }

    internal static bool TryBeats(string text, out double beats)
    {
        beats = 0;
        if (!text.Contains(':') || !AlphaCommandGrammar.TryParseDuration(text, 60f, out var seconds)) return false;
        beats = seconds;
        return true;
    }

    internal static string Number(double value) => Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);
}
