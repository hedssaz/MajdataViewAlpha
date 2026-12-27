using System.IO;
using System.Text;
using MajdataCore;

namespace MajdataEdit;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception error) WriteCrashLog(error); };
        // The fonts named in App.axaml load from the data folder, so it has to exist first.
        DataFolder.Prepare();
        return BuildAvaloniaApp(args.Contains("--batch-worker")).RunDesktop(args, Avalonia.Controls.ShutdownMode.OnMainWindowClose);
    }

    // Also the entry point of the XAML previewer.
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(false);

    internal static AppBuilder BuildAvaloniaApp(bool background) => AppBuilder.Configure<App>()
        .UseAvaloniaNative().UseSkia().UseHarfBuzz()
        // Avalonia's application delegate takes the focus at every start, which a worker must not do.
        .With(new MacOSPlatformOptions { ShowInDock = !background, DisableAvaloniaAppDelegate = background })
        .With(Renderer())
        .AfterPlatformServicesSetup(_ => MajdataMac.FramePacer.Install())
        .With(Fonts());

    // The setting takes effect at the next start, because Avalonia creates its renderer first.
    private static AvaloniaNativePlatformOptions Renderer()
    {
        var software = Environment.GetCommandLineArgs().Contains("--ForceSoftwareRender") ||
            StoredSettings()?[nameof(EditorSetting.RenderMode)]?.ToString() == "1";
        return software ? new() { RenderingMode = [AvaloniaNativeRenderingMode.Software] } : new();
    }

    // Null when the file is missing or damaged; the main window reports that later.
    internal static Newtonsoft.Json.Linq.JObject? StoredSettings()
    {
        try
        {
            var path = AlphaSession.SettingsPath("EditorSetting.json");
            return File.Exists(path) ? Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception error) when (error is IOException or Newtonsoft.Json.JsonException)
        {
            WriteCrashLog(error);
            return null;
        }
    }

    internal static FontManagerOptions Fonts()
    {
        var chinese = new FontFamily("PingFang SC");
        var fixedWidth = new FontFamily("Menlo, PingFang SC");
        var serif = new FontFamily("Songti SC");
        return new FontManagerOptions
        {
            FontFamilyMappings = new Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase)
            {
                ["Consolas"] = fixedWidth, ["Cascadia Mono"] = fixedWidth, ["Cascadia Code"] = fixedWidth, ["Global Monospace"] = fixedWidth,
                ["Microsoft YaHei UI"] = chinese, ["Microsoft YaHei"] = chinese, ["DengXian"] = chinese, ["Segoe UI"] = new("Helvetica Neue"),
                ["SimSun"] = serif, ["NSimSun"] = serif, ["Noto Serif SC"] = serif
            }
        };
    }

    private static string CrashLog => Path.Combine(AlphaSession.DataFolder(AppContext.BaseDirectory), "startup-error.log");

    // The trace is only in the log: with it the box would be taller than the screen.
    internal static void ReportError(Exception error)
    {
        WriteCrashLog(error);
        // Reflection and tasks wrap the exception that says what went wrong.
        while (error is System.Reflection.TargetInvocationException or TypeInitializationException or AggregateException &&
               error.InnerException is { } cause) error = cause;
        System.Windows.MessageBox.Show(error.Message + "\n\n" + CrashLog, MainWindow.GetLocalizedString("UnhandledError"),
            System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
    }

    internal static void WriteCrashLog(Exception error)
    {
        try
        {
            File.AppendAllText(CrashLog,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}]\n{error}\n", Encoding.UTF8);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            // Logging must never replace the original error.
        }
    }
}

// The user may edit, replace or delete skins and fonts there. A new build adds what the folder
// lacks once; later starts leave deletions alone.
internal static class DataFolder
{
    private static readonly string[] required = [App.TitleFontFile, App.LatinFontFile, App.ChineseFontFile];

    internal static void Prepare()
    {
        var program = AppContext.BaseDirectory;
        var data = AlphaSession.DataFolder(program);
        Directory.CreateDirectory(data);
        var stamp = Path.Combine(data, "bundle-version");
        var build = typeof(DataFolder).Module.ModuleVersionId.ToString();
        var known = File.Exists(stamp) && File.ReadAllText(stamp) == build;
        foreach (var folder in new[] { "Fonts", "Skin" })
            if (!known || !Directory.Exists(Path.Combine(data, folder)))
                foreach (var source in Directory.EnumerateFiles(Path.Combine(program, folder), "*", SearchOption.AllDirectories))
                    CopyMissing(source, Path.Combine(data, Path.GetRelativePath(program, source)));
        foreach (var file in required) CopyMissing(Path.Combine(program, "Fonts", file), Path.Combine(data, "Fonts", file));
        CopyMissing(Path.Combine(program, "EditorSetting.json"), Path.Combine(data, "EditorSetting.json"));
        File.WriteAllText(stamp, build);
        // File dialogs and launchers may supply an unrelated working directory.
        Directory.SetCurrentDirectory(data);
    }

    private static void CopyMissing(string source, string target)
    {
        if (File.Exists(target) || !File.Exists(source)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // Editors can start at the same time, and none may see half a file.
        var partial = target + "." + Environment.ProcessId;
        File.Copy(source, partial, true);
        try { File.Move(partial, target); }
        catch (IOException) when (File.Exists(target)) { File.Delete(partial); }
    }
}
