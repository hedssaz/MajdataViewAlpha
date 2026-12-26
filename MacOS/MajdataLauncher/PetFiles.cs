using System.IO;
using MajdataMac;

namespace MajdataLauncher;

// People edit motion.json and add their own pets, which a program bundle does not allow. A new
// build adds what the folder lacks once; later starts leave deletions alone.
internal static class PetFiles
{
    internal static void Prepare()
    {
        if (AppBundles.BundledPets is not { } bundled) return;
        var own = Path.Combine(LauncherService.DataDirectory, "Pets");
        var stamp = Path.Combine(own, ".bundle-version");
        var build = typeof(PetFiles).Module.ModuleVersionId.ToString();
        if (File.Exists(stamp) && File.ReadAllText(stamp) == build || Path.GetFullPath(bundled) == Path.GetFullPath(own)) return;
        foreach (var source in Directory.EnumerateFiles(bundled, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(own, Path.GetRelativePath(bundled, source));
            if (File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            // An interrupted start must not leave half a picture that later starts take for a whole one.
            var partial = target + "." + Environment.ProcessId;
            File.Copy(source, partial, true);
            File.Move(partial, target, true);
        }
        File.WriteAllText(stamp, build);
    }
}
