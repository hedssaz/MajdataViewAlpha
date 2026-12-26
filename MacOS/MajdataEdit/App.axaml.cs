using System.IO;
using System.Windows;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MajdataCore;
using MajdataEdit.Editor;
using WPFLocalizeExtension.Engine;

namespace MajdataEdit;

public partial class App : Application
{
    internal const string TitleFontFile = "FOT-NewRodin Pro EB.otf";
    internal const string LatinFontFile = "FOT-Seurat Pro DB.otf";
    internal const string ChineseFontFile = "MajdataUIRounded-Regular.otf";

    public static FontFamily TitleFontFamily { get; } = FontLibrary.Load(TitleFontFile).Family;
    public static FontFamily UiFontFamily { get; } = CreateUiFont();

    // Seurat supplies the Latin text, numbers and punctuation used on covers. It also has Japanese
    // forms of many Han characters, which must not mix with the Chinese font's.
    private static FontFamily CreateUiFont()
    {
        var chinese = FontLibrary.Load(ChineseFontFile).Family;
        var latin = FontFileCollection.Add(FontSplit.WithoutCharacters(
            FontFiles.CreateLoadCopy(FontFiles.Resolve(LatinFontFile, FontLibrary.DirectoryPath)),
            [(0x2E80, 0x2FFF), (0x3100, 0x312F), (0x31A0, 0x31EF), (0x3400, 0x9FFF), (0xF900, 0xFAFF), (0x20000, 0x2FFFF)])).First();
        return new FontFamily($"{latin}, {chinese}");
    }

    public override void Initialize()
    {
        MajdataSessionUi.SessionTheme.DisableWheelSelection();
        LocalizeDictionary.Instance.SetCurrentThreadCulture = true;
        Dispatcher.UnhandledException += OnUnhandledException;
        AlphaSession.EnsureEditorSession();
        if (AlphaSession.Current is { } session)
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            session.Register(false, process);
        }
        // Messages can appear before the main window has read its settings.
        if (Program.StoredSettings()?[nameof(EditorSetting.Language)]?.ToString() is { Length: > 0 } language)
            LocalizeDictionary.Instance.Culture = new System.Globalization.CultureInfo(language);
        AvaloniaXamlLoader.Load(this);
        // An x:Static element with a key ends up as null in an Avalonia resource dictionary.
        Resources["UiFontFamily"] = UiFontFamily;
        Resources["TitleFontFamily"] = TitleFontFamily;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        ApplyThemeEarly();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
            var window = new MainWindow();
            desktop.MainWindow = window.EnsureNative();
            // The menu exists once the window is shown, and the window reads the language setting.
            window.Loaded += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(MajdataMac.AppMenu.Prepare, Avalonia.Threading.DispatcherPriority.Background);
            // Command+Q and Dock > Quit ask the same questions as the close button. The window
            // closes itself later when it still has to leave a room or finish an export.
            desktop.ShutdownRequested += (_, e) =>
            {
                if (window.CloseAccepted) return;
                e.Cancel = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(window.Close);
            };
        }
        base.OnFrameworkInitializationCompleted();
    }

    // The window reads the setting again when it loads; without this it would first appear in the
    // default theme.
    private static void ApplyThemeEarly()
    {
        var name = Program.StoredSettings()?[nameof(EditorSetting.EditorTheme)]?.ToString();
        ThemeManager.ApplyApplicationResources(ThemeManager.LoadThemeByName(name));
    }

    private static void OnUnhandledException(object sender, Avalonia.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        Program.WriteCrashLog(e.Exception);
        // Reflection and tasks wrap the exception that says what went wrong.
        var error = e.Exception;
        while (error is System.Reflection.TargetInvocationException or TypeInitializationException or AggregateException &&
               error.InnerException is { } cause) error = cause;
        MessageBox.Show(error.Source + " At:\n" + error.Message + "\n" + error.StackTrace,
            MajdataEdit.MainWindow.GetLocalizedString("UnhandledError"), MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
