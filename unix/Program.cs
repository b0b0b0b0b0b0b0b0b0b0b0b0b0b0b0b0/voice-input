using System.Text;
using Avalonia;
using Avalonia.Controls;
using VoiceInput.Desktop;
using VoiceInput.Desktop.Linux;
using VoiceInput.Speech;

namespace VoiceInput;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Directory.CreateDirectory(Paths.Root);
        if (args.Contains("--download"))
        {
            ModelStore.DownloadAsync(Paths.Models, ModelStore.Files, new Progress<double>()).GetAwaiter().GetResult();
            return ModelStore.Ready(Paths.Models) ? 0 : 1;
        }
        if (args is ["--type", var text])
            return TypeAsync(text).GetAwaiter().GetResult() ? 0 : 1;
        using var single = Channel.Claim();
        if (single is null)
            return Channel.Send(args.Contains("--toggle") ? "toggle" : "show") ? 0 : 1;
        AppDomain.CurrentDomain.UnhandledException += (_, error) => Log.Write((Exception)error.ExceptionObject);
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new X11PlatformOptions { WmClass = "voice-input", EnableSessionManagement = false })
            .AfterSetup(_ => App.Channel = single)
            .StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        return 0;
    }

    static async Task<bool> TypeAsync(string text)
    {
        using IDesktop desktop = new LinuxDesktop();
        desktop.Start();
        await Task.Delay(500);
        desktop.Begin();
        var done = await desktop.InsertAsync(text);
        desktop.End();
        await Task.Delay(1000);
        return done;
    }
}
