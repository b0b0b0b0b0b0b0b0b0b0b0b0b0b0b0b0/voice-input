using System.Diagnostics;
using System.Runtime.InteropServices;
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
        if (!NativeLibrary.TryLoad("msvcp140.dll", out _) || !NativeLibrary.TryLoad("vcruntime140_1.dll", out _))
        {
            var answer = MessageBox.Show(
                "Не хватает библиотеки Visual C++ от Microsoft. Открыть страницу загрузки?\n\nПоставь её и запусти программу снова.",
                "Голосовой ввод", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("https://aka.ms/vs/17/release/vc_redist.x64.exe") { UseShellExecute = true });
            Shutdown();
            return;
        }
        _controller = new Controller();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        base.OnExit(e);
    }
}
