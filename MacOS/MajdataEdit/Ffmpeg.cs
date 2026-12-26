using System.IO;

namespace MajdataMac;

// The one place that decides which ffmpeg runs. An app started from Finder has no shell PATH.
internal static class Ffmpeg
{
    internal static string? Find() => Candidates().FirstOrDefault(File.Exists);

    private static IEnumerable<string> Candidates()
    {
        if (Environment.GetEnvironmentVariable("MAJDATA_FFMPEG") is { Length: > 0 } chosen) yield return chosen;
        if (AppBundles.Bundle(AppBundles.ViewName) is { } view)
            yield return Path.Combine(view, "Contents", "Resources", "Data", "StreamingAssets", "Encoders", "macos-arm64", "ffmpeg");
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            yield return Path.Combine(folder.FullName, "Build", "MacOS", "ffmpeg", "bin", "ffmpeg");
        yield return "/opt/homebrew/bin/ffmpeg";
        yield return "/usr/local/bin/ffmpeg";
    }
}
