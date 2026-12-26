using System.Diagnostics;
using System.IO;

namespace MajdataMac;

public static class Finder
{
    public static void Reveal(string path)
    {
        using var process = Process.Start(new ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-R", path } });
    }
}
