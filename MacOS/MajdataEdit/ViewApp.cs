using System.Globalization;
using System.IO;
using MajdataCore;

namespace MajdataEdit;

// Controls the window of MajdataView.app. macOS lets no app move or raise another app's
// window, so View applies the requests Edit leaves in the session folder (MacWindowBridge.cs).
// All rectangles are in points from the top left of the primary display.
internal static class ViewApp
{
    internal readonly record struct Placement(Rect Frame, Size Content, bool Visible);

    internal static string? Executable => AppBundles.Executable(AppBundles.ViewName);

    internal static bool IsReady(AlphaSession session) => File.Exists(Path.Combine(session.DirectoryPath, "view-ready"));

    // An unreadable report is one that View is just writing.
    internal static bool IsVisible(AlphaSession session) =>
        Read(session)?.Visible ?? File.Exists(Path.Combine(session.DirectoryPath, "view-window"));

    // Null until View has a window, and when View is caught in the middle of writing the file.
    internal static Placement? Read(AlphaSession session)
    {
        string text;
        try { text = File.ReadAllText(Path.Combine(session.DirectoryPath, "view-window")); }
        catch (IOException) { return null; }
        var numbers = text.Split(' ').Select(part =>
            double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : double.NaN).ToArray();
        return numbers.Length != 7 || numbers.Any(double.IsNaN) ? null
            : new Placement(new Rect(numbers[0], numbers[1], numbers[2], numbers[3]), new Size(numbers[4], numbers[5]), numbers[6] != 0);
    }

    internal static void SetFrame(AlphaSession session, Rect frame) => Request(session, "view-frame", Text(frame));
    internal static void SetContent(AlphaSession session, Rect content) => Request(session, "view-content", Text(content));
    internal static void SetTitle(AlphaSession session, string title) => Request(session, "view-title", title);
    internal static void Activate(AlphaSession session) => Request(session, "view-activate", "");
    // Keeps the focus where it is. View stays under the editor's window, also when other apps cover both.
    internal static void PlaceBelow(AlphaSession session, nint window) =>
        Request(session, "view-below", window.ToString(CultureInfo.InvariantCulture));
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
