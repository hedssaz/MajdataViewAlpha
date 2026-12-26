using System.IO;
using MajdataCore;
using MajdataMac;

namespace MajdataLauncher;

internal sealed partial class LauncherService
{
    // Every editor registers a session on macOS, so there is never an unpaired one to complete.
    public Task LaunchAsync(IProgress<string> progress, CancellationToken cancellationToken, string? startupOrigin = null)
    {
        LaunchIndependent(startupOrigin);
        progress.Report(L("ReadyAll"));
        return Task.CompletedTask;
    }

    private string? ResolveExecutable(string configured, string name)
    {
        var expanded = Environment.ExpandEnvironmentVariables(configured);
        return AppBundles.Executable(name, expanded.Length == 0 ? null : Path.GetFullPath(expanded, baseDirectory));
    }
    private static string EditCandidates() => AppBundles.EditName;
    private static string ViewCandidates() => AppBundles.ViewName;

    private static void CloseView(AlphaSession session) => File.WriteAllText(Path.Combine(session.DirectoryPath, "view-close"), "");
}
