using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace VoiceInput;

public partial class App : Application
{
    Mutex? _single;
    Controller? _controller;
    EventWaitHandle? _called;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--check"))
        {
            Shutdown(Setup.Check());
            return;
        }
        if (e.Args.Contains("--uninstall") && !Paths.Portable)
        {
            Setup.Uninstall(e.Args.Contains("--quiet"));
            Shutdown();
            return;
        }
        if (Setup.Needed)
        {
            Setup.Install();
            Shutdown();
            return;
        }
        _single = new Mutex(true, "VoiceInput.Single", out var first);
        _called = new EventWaitHandle(false, EventResetMode.AutoReset, "VoiceInput.Show");
        if (!first && !(e.Args.Contains("--updated") && Freed(_single)))
        {
            _called.Set();
            Shutdown();
            return;
        }
        if (!Setup.CanWrite())
        {
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, error) =>
        {
            Log.Write(error.Exception);
            error.Handled = true;
        };
        if (!Loads("msvcp140.dll") || !Loads("vcruntime140_1.dll"))
        {
            var answer = MessageBox.Show(
                "Не хватает библиотеки Visual C++ от Microsoft. Открыть страницу загрузки?\n\nПоставь её и запусти программу снова.",
                "Голосовой ввод", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("https://aka.ms/vs/17/release/vc_redist.x64.exe") { UseShellExecute = true });
            Shutdown();
            return;
        }
        _ = Setup.CleanAsync();
        _controller = new Controller();
        ThreadPool.RegisterWaitForSingleObject(_called,
            (_, _) => Dispatcher.BeginInvoke(() => _controller.Reveal(true)), null, Timeout.Infinite, false);
    }

    static bool Freed(Mutex single)
    {
        try
        {
            return single.WaitOne(15000);
        }
        catch (AbandonedMutexException)
        {
            return true;
        }
    }

    static bool Loads(string library) => NativeLibrary.TryLoad(library, typeof(App).Assembly, null, out _);

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        base.OnExit(e);
    }
}
