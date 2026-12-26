using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace MajdataLauncher;

public partial class App : Application
{
    public override void Initialize()
    {
        MajdataSessionUi.SessionTheme.DisableWheelSelection();
        // One failed action must not end the pet.
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) => { Program.WriteCrashLog(e.Exception); e.Handled = true; };
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window.EnsureNative();
            MajdataMac.PetWindow.StartInBackground();
            // Once the last other window is closed, the keyboard belongs to the program used before.
            Avalonia.Controls.Window.WindowClosedEvent.AddClassHandler<Avalonia.Controls.Window>((closed, _) =>
            {
                if (desktop.Windows.All(open => open == closed || open == desktop.MainWindow)) MajdataMac.PetWindow.GiveBackFocus();
            });
        }
        base.OnFrameworkInitializationCompleted();
    }
}
