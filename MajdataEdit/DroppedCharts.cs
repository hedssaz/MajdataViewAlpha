using System.IO;

namespace MajdataEdit;

internal static class DroppedCharts
{
    // More charts at once are more likely a whole library dropped by mistake than tabs somebody wants.
    internal const int MostInOneFolder = 10;

    // The chart folders among dropped files: a maidata.txt, its folder, or a folder that holds a few such folders.
    internal static string[] FindFolders(IEnumerable<string> paths) =>
        paths.SelectMany(FoldersIn).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    internal static bool IsChart(string path) => Path.GetFileName(path).Equals("maidata.txt", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> FoldersIn(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(path))
            return IsChart(path) ? new[] { Path.GetDirectoryName(path)! } : Array.Empty<string>();
        if (HasChart(path)) return new[] { path };
        var charts = Directory.EnumerateDirectories(path).Where(HasChart).Take(MostInOneFolder + 1).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToArray();
        return charts.Length <= MostInOneFolder ? charts : Array.Empty<string>();
    }

    private static bool HasChart(string folder)
    {
        try { return File.Exists(Path.Combine(folder, "maidata.txt")); }
        catch (UnauthorizedAccessException) { return false; }
    }
}
