using System.IO;
using MajdataCore;

namespace MajdataMac;

// How the launcher, Edit and View find each other and the pets. No UI types, so that every
// program can link this file. The package is
//   MajdataAlpha.app/Contents/MacOS/MajdataLauncher
//   MajdataAlpha.app/Contents/Helpers/App/{MajdataEdit,MajdataView}.app
// and a development build uses the folders of the repository.
internal static class AppBundles
{
    internal const string EditName = "MajdataEdit", ViewName = "MajdataView";

    // The program itself, not the bundle: only a child started directly keeps its process id and
    // environment. "configured" is the path in launcher.json, a bundle or a program.
    internal static string? Executable(string name, string? configured = null)
    {
        var chosen = Environment.GetEnvironmentVariable(name == EditName ? "MAJDATA_EDIT" : "MAJDATA_VIEW");
        return new[] { chosen }.Concat(Packaged(name)).Append(configured).Concat(Development(name))
            .Where(path => !string.IsNullOrWhiteSpace(path)).Select(path => Program(path!, name)).FirstOrDefault(File.Exists);
    }

    // The .app folder around the program, or null for a plain build folder.
    internal static string? Bundle(string name, string? configured = null) =>
        Executable(name, configured) is { } program && program.LastIndexOf(".app/", StringComparison.Ordinal) is > 0 and var end
            ? program[..(end + 4)] : null;

    internal static string LauncherSettings => Path.Combine(AlphaSession.InstallRoot, "launcher.json");

    // The launcher copies the pets here, where they can be edited and added to.
    internal static string PetsFolder => Path.Combine(AlphaSession.InstallRoot, "Pets") is var own && Directory.Exists(own)
        ? own : BundledPets ?? own;

    internal static string? BundledPets
    {
        get
        {
            foreach (var folder in Parents())
                foreach (var place in new[] { "Pets", "MacOS/Pets", "Resources/Pets", "MajdataLauncher/Pets" })
                    if (Path.Combine(folder.FullName, place) is var pets && Directory.Exists(pets)) return pets;
            return null;
        }
    }

    private static string Program(string path, string name) =>
        Directory.Exists(path) ? Path.Combine(path, "Contents", "MacOS", name) : path;

    private static IEnumerable<string> Packaged(string name)
    {
        foreach (var folder in Parents())
            if (folder.Name == "Contents") yield return Path.Combine(folder.FullName, "Helpers", "App", name + ".app");
            else if (folder.Extension == ".app" && folder.Parent != null) yield return Path.Combine(folder.Parent.FullName, name + ".app");
    }

    private static IEnumerable<string> Development(string name)
    {
        foreach (var folder in Parents())
        {
            yield return Path.Combine(folder.FullName, "Build", "MacOS", name + ".app");
            if (name != EditName) continue;
            foreach (var configuration in new[] { "Release", "Debug" })
                yield return Path.Combine(folder.FullName, "MacOS", name, "bin", configuration, "net10.0", "osx-arm64", name);
        }
    }

    private static IEnumerable<DirectoryInfo> Parents()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd('/')); folder != null; folder = folder.Parent) yield return folder;
    }
}
