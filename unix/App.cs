using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Simple;
using Avalonia.Threading;
using VoiceInput.Desktop.Linux;

namespace VoiceInput;

sealed class App : Application
{
    public static Channel? Channel;

    public override void Initialize()
    {
        Name = "Голосовой ввод";
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new SimpleTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Dispatcher.UIThread.UnhandledException += (_, error) =>
        {
            Log.Write(error.Exception);
            error.Handled = true;
        };
        var lifetime = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        var controller = new Controller(new LinuxDesktop(), () => lifetime.Shutdown());
        lifetime.Exit += (_, _) => controller.Dispose();
        Channel?.Listen(command => Dispatcher.UIThread.Post(() =>
        {
            if (command == "toggle")
                controller.Toggle();
            else
                controller.Reveal();
        }));
        base.OnFrameworkInitializationCompleted();
    }
}
