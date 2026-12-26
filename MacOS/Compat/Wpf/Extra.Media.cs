using System.Diagnostics;
using System.IO;

namespace MajdataMac;

// The one place that decides which ffmpeg runs. An app started from Finder has no shell PATH.
public static class Ffmpeg
{
    public static string? Find() => Candidates().FirstOrDefault(File.Exists);

    private static IEnumerable<string> Candidates()
    {
        if (Environment.GetEnvironmentVariable("MAJDATA_FFMPEG") is { Length: > 0 } chosen) yield return chosen;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            yield return Path.Combine(folder.FullName, "Build", "MacOS", "ffmpeg", "bin", "ffmpeg");
        foreach (var view in ViewBundles())
            yield return Path.Combine(view, "Contents", "Resources", "Data", "StreamingAssets", "Encoders", "macos-arm64", "ffmpeg");
        yield return "/opt/homebrew/bin/ffmpeg";
        yield return "/usr/local/bin/ffmpeg";
    }

    private static IEnumerable<string> ViewBundles()
    {
        // MAJDATA_VIEW may name the bundle or the program inside it.
        if (Environment.GetEnvironmentVariable("MAJDATA_VIEW") is { Length: > 0 } chosen)
            for (var folder = new DirectoryInfo(chosen); folder != null; folder = folder.Parent)
                if (folder.Extension == ".app") yield return folder.FullName;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            if (folder.Extension == ".app" && folder.Parent is { } beside) yield return Path.Combine(beside.FullName, "MajdataView.app");
            yield return Path.Combine(folder.FullName, "Build", "MacOS", "MajdataView.app");
        }
    }
}

public static class Finder
{
    public static void Reveal(string path)
    {
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-R", path } });
    }
}
