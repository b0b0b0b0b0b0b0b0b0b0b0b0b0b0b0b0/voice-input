using System.Windows;

namespace VoiceInput;

public partial class App : Application
{
    Mutex? _single;
    Controller? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _single = new Mutex(true, "VoiceInput.Single", out var first);
        if (!first)
        {
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, error) =>
        {
            Log.Write(error.Exception);
            error.Handled = true;
        };
        _controller = new Controller();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        base.OnExit(e);
    }
}
