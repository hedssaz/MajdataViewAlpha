using System.Diagnostics;
using System.IO;

namespace MajdataEdit;

// The chart checker is a Python program and macOS brings no Python new enough to run it.
internal static class PythonLocator
{
    internal static async Task<string?> FindAsync()
    {
        // Apps started from Finder do not get the shell's PATH. /usr/bin/python3 is left out: it is
        // too old, and offers to install the developer tools where they are missing.
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Concat(["/opt/homebrew/bin", "/usr/local/bin", "/Library/Frameworks/Python.framework/Versions/Current/bin",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin")])
            .Where(folder => folder != "/usr/bin").Distinct();
        foreach (var path in folders.Select(folder => Path.Combine(folder, "python3")).Where(File.Exists))
        {
            var info = new ProcessStartInfo(path) { UseShellExecute = false, RedirectStandardError = true };
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add("import sys; sys.exit(sys.version_info < (3, 10))");
            try
            {
                using var process = Process.Start(info)!;
                await process.WaitForExitAsync();
                if (process.ExitCode == 0) return path;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Not an executable; another folder may have a working one.
            }
        }
        return null;
    }
}
