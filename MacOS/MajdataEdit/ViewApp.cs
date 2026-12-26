using System.Globalization;
using System.IO;
using MajdataCore;

namespace MajdataEdit;

// Finds MajdataView.app and controls its window. macOS lets no app move or raise another app's
// window, so View applies the requests Edit leaves in the session folder (MacWindowBridge.cs).
// All rectangles are in points from the top left of the primary display.
internal static class ViewApp
{
    internal readonly record struct Placement(Rect Frame, Size Content);

    internal static string? Bundle => Candidates().FirstOrDefault(Directory.Exists);
    internal static string? Executable => Environment.GetEnvironmentVariable("MAJDATA_VIEW") is { } chosen && File.Exists(chosen)
        ? chosen
        : Bundle is { } bundle && Directory.Exists(Path.Combine(bundle, "Contents", "MacOS"))
            ? Directory.EnumerateFiles(Path.Combine(bundle, "Contents", "MacOS")).FirstOrDefault()
            : null;
    internal static string? StreamingAssets =>
        Bundle is { } bundle ? Path.Combine(bundle, "Contents", "Resources", "Data", "StreamingAssets") : null;

    private static IEnumerable<string> Candidates()
    {
        const string name = "MajdataView.app";
        if (Environment.GetEnvironmentVariable("MAJDATA_VIEW") is { Length: > 0 } chosen)
            yield return chosen.IndexOf(".app/", StringComparison.Ordinal) is > 0 and var end ? chosen[..(end + 4)] : chosen;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (folder.Extension == ".app" && folder.Parent != null) yield return Path.Combine(folder.Parent.FullName, name);
            yield return Path.Combine(folder.FullName, "Build", "MacOS", name);
        }
    }

    internal static bool IsReady(AlphaSession session) => File.Exists(Path.Combine(session.DirectoryPath, "view-ready"));

    // Null until View has a window, and when View is caught in the middle of writing the file.
    internal static Placement? Read(AlphaSession session)
    {
        string text;
        try { text = File.ReadAllText(Path.Combine(session.DirectoryPath, "view-window")); }
        catch (IOException) { return null; }
        var numbers = text.Split(' ').Select(part =>
            double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN).ToArray();
        return numbers.Length != 6 || numbers.Any(double.IsNaN) ? null
            : new Placement(new Rect(numbers[0], numbers[1], numbers[2], numbers[3]), new Size(numbers[4], numbers[5]));
    }

    internal static void SetFrame(AlphaSession session, Rect frame) => Request(session, "view-frame", Text(frame));
    internal static void SetContent(AlphaSession session, Rect content) => Request(session, "view-content", Text(content));
    internal static void SetTitle(AlphaSession session, string title) => Request(session, "view-title", title);
    internal static void Activate(AlphaSession session) => Request(session, "view-activate", "");
    internal static void Close(AlphaSession session) => Request(session, "view-close", "");

    private static string Text(Rect area) =>
        string.Create(CultureInfo.InvariantCulture, $"{area.X} {area.Y} {area.Width} {area.Height}");

    private static void Request(AlphaSession session, string name, string value)
    {
        // View deletes each request as it reads it, so the file has to appear complete.
        var path = Path.Combine(session.DirectoryPath, name);
        var partial = path + "." + Environment.CurrentManagedThreadId;
        File.WriteAllText(partial, value);
        File.Move(partial, path, true);
    }
}
