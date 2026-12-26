using System.IO;
using System.Text;

namespace MajdataLauncher;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception error) WriteCrashLog(error); };
        Directory.CreateDirectory(LauncherService.DataDirectory);
        PetFiles.Prepare();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnLastWindowClose);
    }

    // Also the entry point of the XAML previewer.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseAvaloniaNative().UseSkia().UseHarfBuzz()
        // The pet belongs to no program in the Dock, like a tool window on Windows.
        // Avalonia's application delegate would also take the focus at every start.
        .With(new MacOSPlatformOptions { ShowInDock = false, DisableAvaloniaAppDelegate = true })
        .With(new FontManagerOptions
        {
            FontFamilyMappings = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase) { ["Microsoft YaHei UI"] = new("PingFang SC") }
        });

    internal static void WriteCrashLog(Exception error)
    {
        try
        {
            File.AppendAllText(Path.Combine(LauncherService.DataDirectory, "launcher-error.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}]\n{error}\n", Encoding.UTF8);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Logging must never replace the original error.
        }
    }
}
