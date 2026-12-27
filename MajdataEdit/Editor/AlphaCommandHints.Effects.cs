namespace MajdataEdit.Editor;

internal static partial class AlphaCommandHints
{
    internal static string Language => CurrentLanguage;

    /// <summary>Syntax and full description, as in the completion list.</summary>
    internal static string DescriptionOf(string name)
    {
        var command = Commands.First(command => command.Name == name);
        return command.Signature + "\n" + command.Description;
    }
}
